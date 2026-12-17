using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;
using Xunit;

namespace AsmTool.Tests
{
	public class CliTests : IDisposable
	{
		private readonly string tempDir;

		public CliTests() {
			tempDir = Path.Combine(Path.GetTempPath(), $"asmtool_cli_tests_{Guid.NewGuid():N}");
			Directory.CreateDirectory(tempDir);
		}

		public void Dispose() {
			if (Directory.Exists(tempDir)) {
				Directory.Delete(tempDir, recursive: true);
			}
		}

		private string CreateSampleFirmware(string filename) {
			const ushort hdrSize = 0x30;
			const uint bodySize = 0x100;
			const int bodyStart = hdrSize + 9;
			byte[] img = new byte[bodyStart + (int)bodySize + 8 + 1 + 4 + 16];

			BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(4, 2), hdrSize);
			Encoding.ASCII.GetBytes("2214A_RCFG").CopyTo(img, 6);
			BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(hdrSize + 5, 4), bodySize);
			new byte[] { 0x24, 0x03, 0x22, 0x70, 0x02, 0x40, 0x00 }.CopyTo(img, bodyStart + 0x80);
			Encoding.ASCII.GetBytes("2214A_FW\0").CopyTo(img, bodyStart + 0x87);
			Encoding.ASCII.GetBytes("2214A_FW").CopyTo(img, bodyStart + (int)bodySize);

			byte hsum = 0;
			for (int i = 0; i < hdrSize; i++) hsum += img[i];
			img[hdrSize] = hsum;
			BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(hdrSize + 1, 4), Crc32.HashToUInt32(img.AsSpan(0, hdrSize)));

			int bcsumOff = bodyStart + (int)bodySize + 8;
			byte bsum = 0;
			for (int i = 0; i < bodySize; i++) bsum += img[bodyStart + i];
			img[bcsumOff] = bsum;
			BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(bcsumOff + 1, 4), Crc32.HashToUInt32(img.AsSpan(bodyStart, (int)bodySize)));

			string path = Path.Combine(tempDir, filename);
			File.WriteAllBytes(path, img);
			return path;
		}

		private static (int ExitCode, string Stdout, string Stderr) RunCli(params string[] args) {
			using var stdout = new StringWriter();
			using var stderr = new StringWriter();
			int rc = Program.Run(args, stdout, stderr, allowHardwareProbe: false);
			return (rc, stdout.ToString(), stderr.ToString());
		}

		[Fact]
		public void Help_PrintsUsageAndExitsZero() {
			var (rc, stdout, _) = RunCli("--help");

			Assert.Equal(0, rc);
			Assert.Contains("Usage: AsmTool", stdout);
		}

		[Fact]
		public void NoArgsOrUnknownCommand_PrintsUsageAndExitsNonZero() {
			var noArgs = RunCli();
			Assert.NotEqual(0, noArgs.ExitCode);
			Assert.Contains("Usage: AsmTool", noArgs.Stderr);

			var unknown = RunCli("bogus_cmd");
			Assert.NotEqual(0, unknown.ExitCode);
			Assert.Contains("Unknown command", unknown.Stderr);
		}

		[Fact]
		public void InvalidDeviceOption_ExitsNonZero() {
			var (rc, _, stderr) = RunCli("-d", "not-a-bdf", "flash_read");

			Assert.NotEqual(0, rc);
			Assert.Contains("Invalid PCI address", stderr);
		}

		[Fact]
		public void FwInfo_RunsOfflineAndReportsFirmwareDetails() {
			string fwPath = CreateSampleFirmware("sample.bin");

			var (rc, stdout, stderr) = RunCli("fw_info", fwPath);

			Assert.Equal(0, rc);
			Assert.Equal(string.Empty, stderr);
			Assert.Contains("Checksum OK", stdout);
			Assert.Contains("FW Version: 240322_70_02_40", stdout);
			Assert.Contains("Chip: 0x70: ASM3142", stdout);
		}

		[Fact]
		public void FwSetType_CreatesPatchedCopyAndValidatesChipType() {
			string fwPath = CreateSampleFirmware("orig.bin");
			string expectedPatched = Path.Combine(tempDir, "orig_patched.bin");

			var bad = RunCli("fw_set_type", fwPath, "9999");
			Assert.NotEqual(0, bad.ExitCode);
			Assert.Contains("Unsupported chip type", bad.Stderr);

			var ok = RunCli("fw_set_type", fwPath, "2142");
			Assert.Equal(0, ok.ExitCode);
			Assert.True(File.Exists(expectedPatched));

			var info = RunCli("fw_info", expectedPatched);
			Assert.Equal(0, info.ExitCode);
			Assert.Contains("Checksum OK", info.Stdout);
			Assert.Contains("Chip: 0x50: ASM2142", info.Stdout);

			var origInfo = RunCli("fw_info", fwPath);
			Assert.Contains("Chip: 0x70: ASM3142", origInfo.Stdout);
		}

		[Fact]
		public void FlashWrite_RejectsMissingOrCorruptImagesOffline() {
			var missingArg = RunCli("flash_write");
			Assert.NotEqual(0, missingArg.ExitCode);
			Assert.Contains("Usage: AsmTool flash_write", missingArg.Stderr);

			var missingFile = RunCli("flash_write", Path.Combine(tempDir, "does_not_exist.bin"));
			Assert.NotEqual(0, missingFile.ExitCode);
			Assert.Contains("not found", missingFile.Stderr);

			string fwPath = CreateSampleFirmware("tampered.bin");
			byte[] raw = File.ReadAllBytes(fwPath);
			raw[0x50] ^= 0xFF;
			File.WriteAllBytes(fwPath, raw);

			var badChecksum = RunCli("flash_write", fwPath);
			Assert.NotEqual(0, badChecksum.ExitCode);
			Assert.Contains("checksum/CRC-32 verification failed", badChecksum.Stderr);

			var forceWrongCmd = RunCli("--force", "list");
			Assert.NotEqual(0, forceWrongCmd.ExitCode);
			Assert.Contains("--force", forceWrongCmd.Stderr);

			var resetWrongCmd = RunCli("--reset", "list");
			Assert.NotEqual(0, resetWrongCmd.ExitCode);
			Assert.Contains("--reset", resetWrongCmd.Stderr);
		}
	}
}
