#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
﻿using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace AsmTool
{
	public class AsmDevice {
		public const uint PID_2142 = 0x2142;
		public const uint PID_3142 = 0x3142;
		public const uint PID_3242 = 0x3242;

		public static readonly IReadOnlySet<uint> SupportedPids = new HashSet<uint> {
			PID_2142,
			PID_3142,
			PID_3242
		};

		const uint FIRMWARE_SIZE = 131072; //128k ROM

		private readonly PCIAddress pcidev;
		private readonly uint deviceId;

		/// <summary>
		/// base address register
		/// </summary>
		private readonly PCIBar bar;

		private readonly IAsmIO io;

		public PCIAddress Address => pcidev;
		public uint DeviceId => deviceId;

		public static string GetChipName(uint pid) => pid switch {
			PID_2142 => "ASM2142",
			PID_3142 => "ASM3142",
			PID_3242 => "ASM3242",
			_ => $"0x{pid:X4}"
		};

		public static IReadOnlyList<PciDeviceInfo> FindSupportedDevices(IAsmIO io) {
			var prb = new Prober(io);
			return prb.FindByVendor(Prober.VID_ASMEDIA, SupportedPids);
		}

		public AsmDevice(IAsmIO io) {
			this.io = io;

			Console.WriteLine("Scanning for ASMedia ICs...");
			var devices = FindSupportedDevices(io);
			if (devices.Count == 0) {
				throw new Exception("No ASMedia device detected!");
			}

			var selected = devices[0];
			this.pcidev = selected.Address;
			this.deviceId = selected.DeviceId;
			Console.WriteLine($"Found {GetChipName(selected.DeviceId)} at {pcidev} ({selected.VendorId:X4}:{selected.DeviceId:X4})");

			uint barValue = PCIReadWord(0x10);
			Console.WriteLine($"BAR: {barValue:X8}");

			this.bar = new PCIBar(barValue);
		}

		public const uint PCI_CLASS_USB = 0x0C03;

		public AsmDevice(IAsmIO io, PCIAddress address) {
			this.io = io;
			this.pcidev = address;

			uint ident = PCIReadWord(0x00);
			if (ident == 0xFFFFFFFF) {
				throw new Exception($"No PCI device found at {address}!");
			}

			uint vid = ident & 0xFFFF;
			uint pid = (ident >> 16) & 0xFFFF;
			if (vid != Prober.VID_ASMEDIA) {
				throw new Exception($"PCI device at {address} ({vid:X4}:{pid:X4}) is not an ASMedia device!");
			}

			uint classSubclass = PCIReadWord(0x08) >> 16;
			if (classSubclass != PCI_CLASS_USB) {
				throw new Exception($"PCI device at {address} ({vid:X4}:{pid:X4}) is not a USB controller (class 0x{classSubclass:X4})!");
			}

			if (!SupportedPids.Contains(pid)) {
				Console.Error.WriteLine($"Warning: untested ASMedia USB controller {vid:X4}:{pid:X4} at {pcidev}");
			}

			this.deviceId = pid;
			Console.WriteLine($"Using {GetChipName(pid)} at {pcidev} ({vid:X4}:{pid:X4})");

			uint barValue = PCIReadWord(0x10);
			Console.WriteLine($"BAR: {barValue:X8}");

			this.bar = new PCIBar(barValue);
		}

		public AsmMemory NewMemoryMap(uint offset, uint size) {
			return new AsmMemory(io, this.bar.BaseAddress + offset, size);
		}

		public uint PCIReadWord(uint offset) {
			return io.PCI_Read_DWORD(pcidev, offset);
		}

		public byte PCIReadByte(uint offset) {
			return io.PCI_Read_BYTE(pcidev, offset);
		}

		private static byte[] BuildAsmCommand(
			ASMIOCommand mode, ASMIOFunction function, byte size
		) {
			return new byte[] {
				(byte)mode, (byte)function, size
			};
		}

		private bool WriteRegister(byte[] reg, uint data, uint data2 = 0, uint data3 = 0) {
			return io.WriteCmdALL(pcidev,
				reg[0], reg[1], reg[2],
				data, data2, data3
			);
		}

		private bool WaitWrite(int maxAttempts = 1) {
			for (int attempt = 0; attempt < maxAttempts; attempt++) {
				int rc = io.Wait_Write_Ready(pcidev);
				if (rc == 0) {
					return true;
				}
				if (rc != -1) {
					return false;
				}
			}
			return false;
		}
		
		public unsafe bool WriteMemory(uint address, byte[] bytes) {
			var span = bytes.AsSpan();
			while(span.Length > 0) {
				var length = Math.Min(8, span.Length);
				var reg = BuildAsmCommand(ASMIOCommand.Write, ASMIOFunction.Memory, (byte)length);

				ulong value = 0;
				for (int i = 0; i < length; i++) {
					value |= (ulong)span[i] << (i * 8);
				}

				span = span.Slice(length);

				uint word0 = (uint)(value >> 0);
				uint word1 = (uint)(value >> 32);
				Trace.WriteLine($"W0 is {word0}, W1 is {word1}");

				if (!WriteRegister(reg, address, word0, word1)) {
					return false;
				}
				if (!WaitWrite()) {
					return false;
				}
				address += (uint)length;
			}
						

			return true;
		}

		private byte[]? ReadCommand(ASMIOFunction function, byte size, uint dat0, uint dat1 = 0) {
			if (size == 0 || size > 8) {
				throw new ArgumentOutOfRangeException(nameof(size), "Read size must be between 1 and 8 bytes.");
			}

			var reg = BuildAsmCommand(ASMIOCommand.Read, function, size);
			if (!WriteRegister(reg, dat0, dat1)) {
				Console.Error.WriteLine("WriteRegister failed!");
				return null;
			}

			if (!ReadPacket(size, out byte[]? ack) || ack == null) {
				Console.Error.WriteLine("Failed to read ack!");
				return null;
			}

			if (size == 8) {
				if (!ReadPacket(size, out byte[]? reply) || reply == null) {
					Console.Error.WriteLine("Failed to read reply!");
					return null;
				}
				AsmIOPacket pkt = ReadStructure<AsmIOPacket>(reply);
				byte[] result = new byte[8];
				BitConverter.TryWriteBytes(result.AsSpan(0, 4), pkt.Data1);
				BitConverter.TryWriteBytes(result.AsSpan(4, 4), pkt.Data2);
				return result;
			}

			byte[] data = new byte[size];
			if (!ReadPacketSmall(size, data)) {
				Console.Error.WriteLine("Failed to read data!");
				return null;
			}
			return data;
		}

		public byte[]? ReadMemory(uint address, byte size = 4) {
			return ReadCommand(ASMIOFunction.Memory, size, address);
		}

		public byte[]? ReadSpiRomId(byte rdidCmd = 0x9F, byte rdidDummy = 0x00) {
			return ReadCommand(ASMIOFunction.SpiRomId, 3, rdidDummy, rdidCmd);
		}

		public SpiRomInfo? ProbeSpiRom() {
			byte[]? jedecId = ReadSpiRomId(0x9F, 0x00);
			if (jedecId == null) {
				return null;
			}
			return SpiRomInfo.FromJedecId(jedecId[0], jedecId[1], jedecId[2]);
		}

		public byte? ReadSpiStatusRegister() {
			var reg = BuildAsmCommand(ASMIOCommand.ReadSR, ASMIOFunction.Flash, 2);
			if (!WriteRegister(reg, 0, 0x05, 0)) {
				Console.Error.WriteLine("WriteRegister (ReadSR) failed!");
				return null;
			}

			if (!ReadPacket(2, out byte[]? ack) || ack == null) {
				Console.Error.WriteLine("Failed to read ReadSR ack!");
				return null;
			}

			if (!ReadPacket(2, out byte[]? reply) || reply == null) {
				Console.Error.WriteLine("Failed to read ReadSR reply!");
				return null;
			}

			AsmIOPacket pkt = ReadStructure<AsmIOPacket>(reply);
			return (byte)((pkt.Data1 >> 8) & 0xFF);
		}

		public string? ReadRunningFirmwareVersion() {
			byte[]? fwVer = ReadCommand(ASMIOFunction.FirmwareInfo, 6, 0x80);
			if (fwVer == null) {
				return null;
			}
			return string.Format("{0:X2}{1:X2}{2:X2}_{3:X2}_{4:X2}_{5:X2}",
				fwVer[0], fwVer[1], fwVer[2], fwVer[3], fwVer[4], fwVer[5]);
		}

		public unsafe bool ReadPacketSmall(int wordSize, byte[] data) {
			if (io.Wait_Read_Ready(pcidev) < 0) {
				Console.WriteLine("Wait_Read_Ready failed!");
				return false;
			}

			for (int i = 0; i < wordSize; i++) {
				byte offset = (byte)(0xF0 + i);
				data[i] = io.PCI_Read_BYTE(pcidev, offset);
			}
			// signal read end
			if (!io.PCI_Write_BYTE(pcidev, 0xE0, 1)) {
				Console.WriteLine("PCI_Write_BYTE failed!");
				return false;
			}

			return true;
		}

		public unsafe bool ReadPacket(uint wordSize, out byte[]? data) {
			data = null;

			if (io.Wait_Read_Ready(pcidev) < 0) {
				Console.WriteLine("Wait_Read_Ready failed!");
				return false;
			}

			data = new byte[0x2C];
			fixed (byte* ptr = data) {
				if (!io.ReadCMD(pcidev, new IntPtr(ptr))) {
					Console.WriteLine("ReadCMD failed!");
					data = null;
					return false;
				}
			}
			return true;
		}

		private static unsafe T? ReadStructure<T>(byte[] data) {
			fixed (byte* ptr = data) {
				return Marshal.PtrToStructure<T>(new IntPtr(ptr));
			}
		}

		public unsafe bool DumpFirmware(string filename) {
			uint num_reads = FIRMWARE_SIZE / 8;

			using var fs = new FileStream(filename, FileMode.Create, FileAccess.Write, FileShare.Read);
			using var bw = new BinaryWriter(fs);
			for (uint i=0; i<num_reads; i++) {
				if (!SPIReadQword(i * 8, out ulong qword)) {
					Console.Error.WriteLine($"Invalid SPI Read at offset 0x{i * 8:X}");
					return false;
				}
				bw.Write(qword);
			}

			return true;
		}

		public bool SPIReadQword(uint offset, out ulong qword) {
			qword = 0;

			byte wordSize = 0x8;
			var SPIReg = BuildAsmCommand(ASMIOCommand.Read, ASMIOFunction.Flash, wordSize);
			if (!WriteRegister(SPIReg, offset)) {
				Console.WriteLine("WriteRegister failed!");
				return false;
			}

			if(!ReadPacket(wordSize, out byte[]? ack) || ack == null) {
				Console.WriteLine("Failed to read ack!");
				return false;
			}

			if(!ReadPacket(wordSize, out byte[]? reply) || reply == null) {
				Console.WriteLine("Failed to read reply!");
				return false;
			}

			AsmIOPacket pkt = ReadStructure<AsmIOPacket>(reply);
			
			// assemble qword in little endian order due to BinaryWriter being LE only
			qword = ((ulong)(pkt.Data2) << 32) | pkt.Data1;

			return true;
		}

		public bool SetSpiPageSize(byte pageSize) {
			var reg = BuildAsmCommand(ASMIOCommand.SpiSetPageSize, ASMIOFunction.Flash, 1);
			return WriteRegister(reg, 0, pageSize, 0) && WaitWrite();
		}

		public bool SendSpiInstruction(byte opcode) {
			var reg = BuildAsmCommand(ASMIOCommand.SpiInstruction, ASMIOFunction.Flash, 1);
			return WriteRegister(reg, 0, opcode, 0) && WaitWrite();
		}

		public bool SetSpiWriteProtect(bool enable) {
			const byte SPI_CMD_WREN = 0x06;
			const byte SPI_CMD_WRDI = 0x04;

			if (!SendSpiInstruction(SPI_CMD_WREN)) {
				Console.Error.WriteLine("Failed to send SPI WREN instruction.");
				return false;
			}
			Thread.Sleep(200);

			uint ctrlByte = enable ? 0x9Cu : 0x00u;
			uint wrsrVal = (ctrlByte << 8) | 0x0301u;
			var reg = BuildAsmCommand(ASMIOCommand.SpiWriteSR, ASMIOFunction.Flash, 2);
			if (!WriteRegister(reg, 0, wrsrVal, 0) || !WaitWrite()) {
				Console.Error.WriteLine("Failed to write SPI status register.");
				return false;
			}
			Thread.Sleep(200);

			if (enable) {
				if (!SendSpiInstruction(SPI_CMD_WRDI)) {
					Console.Error.WriteLine("Warning: failed to send SPI WRDI instruction.");
				}
				Thread.Sleep(200);
			}

			byte? sr = ReadSpiStatusRegister();
			if (sr.HasValue) {
				if (!enable && (sr.Value & 0x9C) != 0) {
					Console.Error.WriteLine($"SPI write protection is still enabled after WRSR (SR=0x{sr.Value:X2}).");
					return false;
				}
				if (enable && (sr.Value & 0x9C) == 0) {
					Console.Error.WriteLine($"Warning: SPI write protection bits did not set after WRSR (SR=0x{sr.Value:X2}).");
				}
			}

			return true;
		}

		public SpiRomInfo? InitSpiRom() {
			if (!SetSpiPageSize(128)) {
				Console.Error.WriteLine("Failed to set default SPI page size (128).");
				return null;
			}

			var rom = ProbeSpiRom();
			if (rom == null) {
				Console.Error.WriteLine("Failed to identify SPI flash chip.");
				return null;
			}

			if (rom.RequiresSmallPageSize) {
				if (!SetSpiPageSize(32)) {
					Console.Error.WriteLine("Failed to set small SPI page size (32).");
					return null;
				}
			}

			return rom;
		}

		public bool EraseSpiRange(SpiRomInfo rom, uint offset, int length, int retry = 0) {
			if (length <= 0) {
				throw new ArgumentOutOfRangeException(nameof(length), "Erase length must be positive.");
			}
			int sectorSize = rom.SectorSize;
			if (offset % (uint)sectorSize != 0) {
				Console.Error.WriteLine($"Erase offset 0x{offset:X} is not aligned to sector size 0x{sectorSize:X}.");
				return false;
			}
			if ((ulong)offset + (ulong)length > (ulong)rom.SizeBytes) {
				Console.Error.WriteLine($"Erase range 0x{offset:X}..0x{offset + (uint)length:X} exceeds flash size 0x{rom.SizeBytes:X}.");
				return false;
			}

			int totalSectors = (length + sectorSize - 1) / sectorSize;
			int maxBatch = rom.IsSlowErase ? 8 : 16;
			uint romInfo1 = rom.RomInfo1;
			uint romInfo2 = rom.RomInfo2;

			int erased = 0;
			uint curOffset = offset;
			while (erased < totalSectors) {
				int batch = Math.Min(totalSectors - erased, maxBatch);
				if (rom.IsSlowErase && totalSectors > 1 && batch == totalSectors) {
					batch = totalSectors / 2;
				}

				var reg = BuildAsmCommand(ASMIOCommand.SectorErase, ASMIOFunction.Flash, (byte)batch);
				if (!WriteRegister(reg, curOffset, romInfo1, romInfo2) || !WaitWrite(maxAttempts: 5)) {
					Console.Error.WriteLine($"SPI sector erase failed at offset 0x{curOffset:X} (sectors={batch}).");
					return false;
				}

				erased += batch;
				curOffset += (uint)(batch * sectorSize);

				if (rom.IsSlowErase && erased < totalSectors) {
					Thread.Sleep(5 * rom.EraseDelay * (retry + 1));
				}
			}

			Thread.Sleep(500);
			return true;
		}

		public bool WriteSpiSection(SpiRomInfo rom, uint offset, ReadOnlySpan<byte> data, int retry = 0) {
			if (data.IsEmpty) {
				return true;
			}
			if ((ulong)offset + (ulong)data.Length > (ulong)rom.SizeBytes) {
				Console.Error.WriteLine($"Write range 0x{offset:X}..0x{offset + (uint)data.Length:X} exceeds flash size 0x{rom.SizeBytes:X}.");
				return false;
			}

			if (rom.IsSst) {
				byte[]? ram = ReadMemory(0xF341, 1);
				if (ram == null) {
					Console.Error.WriteLine("Failed to read 8051 RAM 0xF341 for SST flash write.");
					return false;
				}
				uint sstParam = (uint)((retry << 7) + ((ram[0] & 2) != 0 ? 128 : 240));
				var startReg = BuildAsmCommand(ASMIOCommand.SpiWriteStartSst, ASMIOFunction.Flash, 0);
				if (!WriteRegister(startReg, offset, sstParam, 0) || !WaitWrite()) {
					Console.Error.WriteLine($"SST SPI write start failed at offset 0x{offset:X}.");
					return false;
				}
			} else {
				var startReg = BuildAsmCommand(ASMIOCommand.SpiWriteStart, ASMIOFunction.Flash, 0);
				if (!WriteRegister(startReg, offset, 0, 0) || !WaitWrite()) {
					Console.Error.WriteLine($"SPI write start failed at offset 0x{offset:X}.");
					return false;
				}
			}

			var writeReg = BuildAsmCommand(ASMIOCommand.SectorWrite, ASMIOFunction.Flash, 8);
			int pos = 0;
			int remaining = data.Length;
			while (remaining > 8) {
				uint word0 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos, 4));
				uint word1 = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(pos + 4, 4));
				uint curOffset = offset + (uint)pos;
				if (!WriteRegister(writeReg, curOffset, word0, word1) || !WaitWrite()) {
					Console.Error.WriteLine($"SPI write failed at offset 0x{curOffset:X}.");
					return false;
				}
				pos += 8;
				remaining -= 8;
			}

			Span<byte> tail = stackalloc byte[8];
			data.Slice(pos, remaining).CopyTo(tail);
			uint tailWord0 = BinaryPrimitives.ReadUInt32LittleEndian(tail.Slice(0, 4));
			uint tailWord1 = BinaryPrimitives.ReadUInt32LittleEndian(tail.Slice(4, 4));
			uint endOffset = offset + (uint)pos;
			var endReg = BuildAsmCommand(ASMIOCommand.SpiWriteEnd, ASMIOFunction.Flash, (byte)remaining);
			if (!WriteRegister(endReg, endOffset, tailWord0, tailWord1) || !WaitWrite()) {
				Console.Error.WriteLine($"SPI write end failed at offset 0x{endOffset:X}.");
				return false;
			}

			return true;
		}

		public bool VerifySpiRange(uint offset, ReadOnlySpan<byte> expected) {
			Span<byte> actualBuf = stackalloc byte[8];
			for (int pos = 0; pos < expected.Length; pos += 8) {
				uint curOffset = offset + (uint)pos;
				ulong qword = 0;
				bool readOk = false;
				for (int attempt = 0; attempt < 3; attempt++) {
					if (SPIReadQword(curOffset, out qword)) {
						readOk = true;
						break;
					}
					Thread.Sleep(10);
				}
				if (!readOk) {
					Console.Error.WriteLine($"SPI verify read failed at offset 0x{curOffset:X}.");
					return false;
				}

				BinaryPrimitives.WriteUInt64LittleEndian(actualBuf, qword);
				int cmpLen = Math.Min(8, expected.Length - pos);
				for (int i = 0; i < cmpLen; i++) {
					if (actualBuf[i] != expected[pos + i]) {
						Console.Error.WriteLine(
							$"SPI verify mismatch at offset 0x{curOffset + (uint)i:X}: expected 0x{expected[pos + i]:X2}, read 0x{actualBuf[i]:X2}.");
						return false;
					}
				}
			}

			return true;
		}

		public bool WriteSpiRange(SpiRomInfo rom, uint offset, ReadOnlySpan<byte> data, int maxRetries = 3) {
			if (data.IsEmpty) {
				return true;
			}
			int sectionMax = rom.SectorUnits << 16;
			int written = 0;
			while (written < data.Length) {
				int chunkLen = Math.Min(sectionMax, data.Length - written);
				uint chunkOffset = offset + (uint)written;
				ReadOnlySpan<byte> chunk = data.Slice(written, chunkLen);

				bool ok = false;
				for (int retry = 0; retry < maxRetries; retry++) {
					if (retry > 0) {
						Console.Error.WriteLine($"Retrying section 0x{chunkOffset:X5}..0x{chunkOffset + (uint)chunkLen - 1:X5} (attempt {retry + 1}/{maxRetries})...");
						Thread.Sleep(200);
					}

					Console.Write($"Section 0x{chunkOffset:X5}..0x{chunkOffset + (uint)chunkLen - 1:X5}: erasing...");
					if (!EraseSpiRange(rom, chunkOffset, chunkLen, retry)) {
						Console.WriteLine(" FAILED");
						continue;
					}
					Thread.Sleep(500);

					Console.Write(" writing...");
					if (!WriteSpiSection(rom, chunkOffset, chunk, retry)) {
						Console.WriteLine(" FAILED");
						continue;
					}

					Console.Write(" verifying...");
					if (!VerifySpiRange(chunkOffset, chunk)) {
						Console.WriteLine(" FAILED");
						continue;
					}

					Console.WriteLine(" OK");
					ok = true;
					break;
				}

				if (!ok) {
					return false;
				}

				written += chunkLen;
			}

			return true;
		}

		public bool WriteFirmware(string filename, bool force = false) {
			if (!File.Exists(filename)) {
				Console.Error.WriteLine($"Firmware file not found: {filename}");
				return false;
			}

			if (!force) {
				using var fw = new AsmFirmware(filename);
				if (!fw.IsChecksumValid) {
					Console.Error.WriteLine("Firmware checksum/CRC-32 verification failed (use --force to override).");
					return false;
				}
				if (!fw.MatchesDeviceId(deviceId)) {
					Console.Error.WriteLine(
						$"Firmware chip type 0x{fw.FirmwareChipId:X2} ({fw.FirmwareVersionString}) does not match controller {GetChipName(deviceId)} (0x{deviceId:X4}); use fw_set_type or --force to override.");
					return false;
				}
				Console.WriteLine($"Firmware image: {fw.FirmwareVersionString} ({fw.Signature})");
			}

			byte[] image = File.ReadAllBytes(filename);
			if (image.Length == 0) {
				Console.Error.WriteLine("Firmware file is empty.");
				return false;
			}

			var rom = InitSpiRom();
			if (rom == null) {
				return false;
			}

			Console.WriteLine($"SPI Flash ID: {rom.IdString} ({rom.SizeBytes / 1024} KB, sector size: {rom.SectorSize / 1024} KB)");
			if (image.Length > rom.SizeBytes) {
				Console.Error.WriteLine($"Firmware image ({image.Length} bytes) exceeds SPI flash capacity ({rom.SizeBytes} bytes).");
				return false;
			}

			if (!SetSpiWriteProtect(false)) {
				return false;
			}

			try {
				return WriteSpiRange(rom, 0, image);
			} finally {
				Console.WriteLine("Re-enabling SPI write protection...");
				SetSpiWriteProtect(true);
			}
		}

		public bool ResetDevice() {
			if (!io.PCI_Write_BYTE(pcidev, 0xE0, 0)
				|| !io.PCI_Write_DWORD(pcidev, 0xF0, 0)
				|| !io.PCI_Write_DWORD(pcidev, 0xF4, 0)
				|| !io.PCI_Write_DWORD(pcidev, 0xF8, 0)
				|| !io.PCI_Write_DWORD(pcidev, 0xFC, 0)) {
				Console.Error.WriteLine("Failed to clear PCI command registers before reset.");
				return false;
			}

			(uint ramResetAddr, uint cpuResetAddr) = deviceId switch {
				PID_2142 or PID_3142 or 0x214C or 0x3042 => (0x15040u, 0x15042u),
				PID_3242 or 0x3241 => (0xF340u, 0x15042u),
				_ => (0xF340u, 0xF342u)
			};

			if (!WriteMemory(ramResetAddr, new byte[] { 0x02 })) {
				Console.Error.WriteLine($"Failed to write RAM reset register 0x{ramResetAddr:X}.");
				return false;
			}

			byte[]? verify = ReadMemory(ramResetAddr, 1);
			if (verify == null || verify[0] != 0x02) {
				Console.Error.WriteLine($"RAM reset register verify failed at 0x{ramResetAddr:X} (read 0x{verify?[0]:X2}).");
				return false;
			}

			Thread.Sleep(50);

			if (!WriteMemory(cpuResetAddr, new byte[] { 0x01 })) {
				Console.Error.WriteLine($"Failed to write CPU reset register 0x{cpuResetAddr:X}.");
				return false;
			}

			Thread.Sleep(500);
			return true;
		}

		public bool DumpMemory(string filename = "mem.bin") {
			const int MEM_SIZE = 128 * 1024;
			using var fh = new FileStream(filename,
				FileMode.Create, FileAccess.Write, FileShare.Read);

			const int wordSize = 4;
			for (int i = 0; i < MEM_SIZE; i += wordSize) {
				var data = ReadMemory((uint)i);
				if (data == null) {
					Console.Error.WriteLine($"Failed to read memory at offset 0x{i:X}");
					return false;
				}
				fh.Write(data);
			}
			return true;
		}
	}
}
