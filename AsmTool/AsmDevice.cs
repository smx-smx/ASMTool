#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
﻿using System;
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

		private bool WaitWrite() {
			if(io.Wait_Write_Ready(pcidev) < 0) {
				return false;
			}
			return true;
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
