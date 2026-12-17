using System.Buffers.Binary;
using System.IO.Hashing;
using System.Text;
using Xunit;

namespace AsmTool.Tests
{
	public class AsmFirmwareTests : IDisposable
	{
		private readonly string tempDir;

		public AsmFirmwareTests() {
			tempDir = Path.Combine(Path.GetTempPath(), $"asmtool_fw_tests_{Guid.NewGuid():N}");
			Directory.CreateDirectory(tempDir);
		}

		public void Dispose() {
			if (!Directory.Exists(tempDir)) {
				return;
			}
			foreach (var file in Directory.GetFiles(tempDir)) {
				File.SetAttributes(file, FileAttributes.Normal);
			}
			Directory.Delete(tempDir, recursive: true);
		}

		private string WriteTempImage(string name, byte[] data) {
			string path = Path.Combine(tempDir, name);
			File.WriteAllBytes(path, data);
			return path;
		}

		private static byte SumBytes(ReadOnlySpan<byte> data) {
			byte sum = 0;
			foreach (byte b in data) {
				sum += b;
			}
			return sum;
		}

		private static byte[] CreateFirmwareImage(
			string magic = "2214A_RCFG",
			ushort headerSize = 0x30,
			uint bodySize = 0x100,
			byte chipType = (byte)AsmFirmwareChipType.Asm3142,
			string fwName = "2214A_FW",
			string footer = "2214A_FW"
		) {
			bool shortLen = magic is "U2104_RCFG" or "2104B_RCFG" or "2114A_RCFG";
			int bodyStartOff = shortLen ? 7 : 9;
			int bodyStart = headerSize + bodyStartOff;
			byte[] img = new byte[bodyStart + (int)bodySize + 8 + 1 + 4 + 16];

			BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(4, 2), headerSize);
			Encoding.ASCII.GetBytes(magic).CopyTo(img, 6);

			if (shortLen) {
				BinaryPrimitives.WriteUInt16LittleEndian(img.AsSpan(headerSize + 5, 2), (ushort)bodySize);
			} else {
				BinaryPrimitives.WriteUInt32LittleEndian(img.AsSpan(headerSize + 5, 4), bodySize);
			}

			for (int i = 0; i < bodySize; i++) {
				img[bodyStart + i] = (byte)(((i + 1) * 37) & 0xFF);
			}

			int verOff = bodyStart + 0x80;
			new byte[] { 0x24, 0x03, 0x22, chipType, 0x02, 0x40, 0x00 }.CopyTo(img, verOff);
			Encoding.ASCII.GetBytes(fwName + "\0").CopyTo(img, verOff + 7);
			Encoding.ASCII.GetBytes(footer).CopyTo(img, bodyStart + (int)bodySize);

			img[headerSize] = SumBytes(img.AsSpan(0, headerSize));
			BinaryPrimitives.WriteUInt32LittleEndian(
				img.AsSpan(headerSize + 1, 4),
				Crc32.HashToUInt32(img.AsSpan(0, headerSize))
			);

			int bodyCsumOff = bodyStart + (int)bodySize + 8;
			img[bodyCsumOff] = SumBytes(img.AsSpan(bodyStart, (int)bodySize));
			BinaryPrimitives.WriteUInt32LittleEndian(
				img.AsSpan(bodyCsumOff + 1, 4),
				Crc32.HashToUInt32(img.AsSpan(bodyStart, (int)bodySize))
			);

			return img;
		}

		private static string Inspect(AsmFirmware fw) {
			using var sw = new StringWriter();
			fw.PrintInfo(null, sw);
			return sw.ToString();
		}

		[Theory]
		[InlineData((ushort)0x30)]
		[InlineData((ushort)0x40)]
		[InlineData((ushort)0x50)]
		public void Inspect_Gen2Image_ReportsMetadataAndValidIntegrity(ushort headerSize) {
			string path = WriteTempImage($"gen2_{headerSize:X}.bin", CreateFirmwareImage(headerSize: headerSize));

			using var fw = new AsmFirmware(path);
			string info = Inspect(fw);

			Assert.Contains("Checksum OK", info);
			Assert.Contains("Signature: 2214A_RCFG", info);
			Assert.Contains("FW Version: 240322_70_02_40", info);
			Assert.Contains("FW Name: 2214A_FW", info);
			Assert.Contains("Footer: 2214A_FW", info);
			Assert.Contains("Chip: 0x70: ASM3142", info);
		}

		[Theory]
		[InlineData("U2104_RCFG", "U2104_FW")]
		[InlineData("2104B_RCFG", "2104B_FW")]
		[InlineData("2114A_RCFG", "2114A_FW")]
		public void Inspect_Gen1Image_ReportsMetadataAndFooter(string magic, string name) {
			string path = WriteTempImage($"gen1_{magic}.bin", CreateFirmwareImage(
				magic: magic,
				chipType: (byte)AsmFirmwareChipType.Asm2142,
				fwName: name,
				footer: name
			));

			using var fw = new AsmFirmware(path);
			string info = Inspect(fw);

			Assert.Contains("Checksum OK", info);
			Assert.Contains($"Signature: {magic}", info);
			Assert.Contains($"FW Name: {name}", info);
			Assert.Contains($"Footer: {name}", info);
		}

		[Fact]
		public void Inspect_Asm3242Image_ReportsMetadataAndChip() {
			string path = WriteTempImage("asm3242.bin", CreateFirmwareImage(
				magic: "2324A_RCFG",
				headerSize: 0x40,
				chipType: (byte)AsmFirmwareChipType.Asm3242,
				fwName: "2324A_FW",
				footer: "2324A_FW"
			));

			using var fw = new AsmFirmware(path);
			string info = Inspect(fw);

			Assert.Contains("Checksum OK", info);
			Assert.Contains("Signature: 2324A_RCFG", info);
			Assert.Contains("FW Version: 240322_83_02_40", info);
			Assert.Contains("FW Name: 2324A_FW", info);
			Assert.Contains("Footer: 2324A_FW", info);
			Assert.Contains("Chip: 0x83: ASM3242", info);
		}

		[Fact]
		public void Inspect_UnknownChipId_PrintsHexIdWithoutThrowing() {
			string path = WriteTempImage("unknown_chip.bin", CreateFirmwareImage(
				magic: "2114A_RCFG",
				chipType: 0x30,
				fwName: "2114A_FW",
				footer: "2114A_FW"
			));

			using var fw = new AsmFirmware(path);
			string info = Inspect(fw);

			Assert.Contains("Checksum OK", info);
			Assert.Contains("Footer: 2114A_FW", info);
			Assert.Contains("Chip: 0x30: Unknown", info);
		}

		[Fact]
		public void SetChipType_RoundTripsBetween2142And3142_KeepingImageValid() {
			string path = WriteTempImage("convert.bin", CreateFirmwareImage(
				headerSize: 0x40,
				chipType: (byte)AsmFirmwareChipType.Asm3142
			));

			using (var fw = new AsmFirmware(path, writable: true)) {
				fw.SetChipType(AsmFirmwareChipType.Asm2142);
			}
			using (var fw = new AsmFirmware(path)) {
				string info = Inspect(fw);
				Assert.Contains("Checksum OK", info);
				Assert.Contains("FW Version: 240322_50_02_40", info);
				Assert.Contains("Chip: 0x50: ASM2142", info);
			}

			using (var fw = new AsmFirmware(path, writable: true)) {
				fw.SetChipType(AsmFirmwareChipType.Asm3142);
			}
			using (var fw = new AsmFirmware(path)) {
				string info = Inspect(fw);
				Assert.Contains("Checksum OK", info);
				Assert.Contains("FW Version: 240322_70_02_40", info);
				Assert.Contains("Chip: 0x70: ASM3142", info);
			}
		}

		[Fact]
		public void Inspect_TamperedHeaderOrBody_ReportsIntegrityMismatch() {
			byte[] tamperedHeader = CreateFirmwareImage();
			tamperedHeader[0x10] ^= 0xFF;
			using (var fw = new AsmFirmware(WriteTempImage("bad_hdr_data.bin", tamperedHeader))) {
				Assert.Contains("!! WARNING: Checksum Mismatch", Inspect(fw));
			}

			byte[] tamperedBody = CreateFirmwareImage();
			tamperedBody[0x39 + 0x10] ^= 0xFF;
			using (var fw = new AsmFirmware(WriteTempImage("bad_body_data.bin", tamperedBody))) {
				Assert.Contains("!! WARNING: Checksum Mismatch", Inspect(fw));
			}
		}

		[Fact]
		public void Inspect_ReadOnlyImage_SucceedsAndRejectsModification() {
			string path = WriteTempImage("readonly.bin", CreateFirmwareImage());
			File.SetAttributes(path, FileAttributes.ReadOnly);

			using var fw = new AsmFirmware(path);
			Assert.Contains("Checksum OK", Inspect(fw));
			Assert.Throws<InvalidOperationException>(() => fw.SetChipType(AsmFirmwareChipType.Asm2142));
		}

		[Fact]
		public void Open_InvalidImage_ThrowsInvalidData() {
			string truncated = WriteTempImage("truncated.bin", new byte[10]);
			Assert.Throws<InvalidDataException>(() => new AsmFirmware(truncated));
		}

		[Fact]
		public void IntegrityAndChipMatch_ValidateImageBeforeFlashing() {
			byte[] valid2142 = CreateFirmwareImage(chipType: (byte)AsmFirmwareChipType.Asm2142);
			using (var fw = new AsmFirmware(WriteTempImage("valid_2142.bin", valid2142))) {
				Assert.True(fw.IsChecksumValid);
				Assert.True(fw.MatchesDeviceId(AsmDevice.PID_2142));
				Assert.False(fw.MatchesDeviceId(AsmDevice.PID_3142));
				Assert.False(fw.MatchesDeviceId(AsmDevice.PID_3242));
			}

			byte[] valid3242 = CreateFirmwareImage(
				magic: "2324A_RCFG",
				chipType: (byte)AsmFirmwareChipType.Asm3242,
				fwName: "2324A_FW",
				footer: "2324A_FW"
			);
			using (var fw = new AsmFirmware(WriteTempImage("valid_3242.bin", valid3242))) {
				Assert.True(fw.IsChecksumValid);
				Assert.True(fw.MatchesDeviceId(AsmDevice.PID_3242));
				Assert.False(fw.MatchesDeviceId(AsmDevice.PID_2142));
			}

			byte[] corrupt = CreateFirmwareImage();
			corrupt[0x50] ^= 0x01;
			using (var fw = new AsmFirmware(WriteTempImage("corrupt.bin", corrupt))) {
				Assert.False(fw.IsChecksumValid);
			}
		}
	}
}
