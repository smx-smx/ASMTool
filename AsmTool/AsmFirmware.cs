#region License
/*
 * Copyright (C) 2023 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
using Smx.SharpIO;
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.IO.Hashing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AsmTool
{
	public enum AsmFirmwareChipType : byte {
		Asm2142 = 0x50,
		Asm3142 = 0x70,
		Asm3242 = 0x83
	}

	public class AsmFirmware : IDisposable
	{
		private readonly string filePath;
		private readonly bool writable;
		private readonly MFile mf;
		private readonly SpanStream stream;

		private const string MAGIC_ASM1042 = "U2104_RCFG";
		private const string MAGIC_ASM1042A = "2104B_RCFG";
		private const string MAGIC_GEN1 = "2114A_RCFG";
		private const string MAGIC_GEN2 = "2214A_RCFG";
		private const string MAGIC_GEN2X2 = "2324A_RCFG";

		private Span<byte> Span {
			get {
				return mf.Span.Memory.Span;
			}
		}

		public AsmFirmware(string firmwarePath, bool writable = false) {
			filePath = firmwarePath;
			this.writable = writable;
			var access = writable ? (FileAccess.Read | FileAccess.Write) : FileAccess.Read;
			mf = MFile.Open(firmwarePath, FileMode.Open, access, FileShare.Read);
			try {
				stream = new SpanStream(mf);
				ValidateLayout();
			} catch {
				mf.Dispose();
				throw;
			}
		}

		private void ValidateLayout() {
			if (Span.Length < 16) {
				throw new InvalidDataException($"Firmware file is too small ({Span.Length} bytes)");
			}
			int hdrSize = HeaderSize;
			if (hdrSize < 16 || hdrSize + BodyStartOffset > Span.Length) {
				throw new InvalidDataException($"Invalid firmware header size 0x{hdrSize:X}");
			}
			ulong bodyStart = (ulong)BodyStart;
			ulong bodySize = BodySize;
			if (bodySize < 0x87 || bodyStart + bodySize + 9 > (ulong)Span.Length) {
				throw new InvalidDataException($"Invalid firmware body size 0x{bodySize:X}");
			}
		}

		private void UpdateChecksum() {
			if (!writable) {
				throw new InvalidOperationException("Firmware image was opened read-only");
			}
			Span[HeaderChecksumOffset] = ComputeHeaderChecksum();
			BinaryPrimitives.WriteUInt32LittleEndian(Span.Slice(HeaderCrc32Offset, 4), ComputeHeaderCrc32());
			Span[BodyChecksumOffset] = ComputeBodyChecksum();
			if (HasBodyCrc32) {
				BinaryPrimitives.WriteUInt32LittleEndian(Span.Slice(BodyCrc32Offset, 4), ComputeBodyCrc32());
			}
		}

		public void SetChipType(AsmFirmwareChipType type) {
			if (!writable) {
				throw new InvalidOperationException("Firmware image was opened read-only");
			}
			Span[FirmwareVersionOffset + 3] = (byte)type;
			UpdateChecksum();
		}

		private byte[] GetFirmwareVersion() {
			var fwVer = stream.PerformAt(FirmwareVersionOffset, () => {
				return stream.ReadBytes(6);
			});
			return fwVer;
		}

		private byte GetFirmwareChipId() {
			var fwVer = GetFirmwareVersion();
			return fwVer[3];
		}

		private string GetFirmwareVersionString() {
			var fwVer = GetFirmwareVersion();
			return string.Format("{0:X2}{1:X2}{2:X2}_{3:X2}_{4:X2}_{5:X2}",
				// firmware version
				fwVer[0], fwVer[1], fwVer[2],
				// chip type (0x50: 2142, 0x70: 3142)
				fwVer[3],
				// unk (chip sub-type?)
				fwVer[4],
				fwVer[5]
			);
		}

		private string GetFirmwareName() {
			var fwChipName = stream.PerformAt(FirmwareVersionOffset + 7, () => {
				return stream.ReadCString(Encoding.ASCII);
			});
			return fwChipName;
		}

		private string ReadFooterSignature() {
			var offset = BodyStart + BodySize;
			return stream.PerformAt(offset, () => {
				return stream.ReadString(8, Encoding.ASCII);
			});
		}

		private string ReadStringSignature() {
			return stream.PerformAt(6, () => { 
				return stream.ReadString(10, Encoding.ASCII);
			});
		}

		private ushort HeaderSize => BinaryPrimitives.ReadUInt16LittleEndian(Span.Slice(4, 2));

		private bool HasShortBodyLength {
			get {
				string magic = ReadStringSignature();
				return magic == MAGIC_ASM1042
					|| magic == MAGIC_ASM1042A
					|| magic == MAGIC_GEN1;
			}
		}

		private int BodyStartOffset => HasShortBodyLength ? 7 : 9;
		private int BodyStart => HeaderSize + BodyStartOffset;
		private int FirmwareVersionOffset => BodyStart + 0x80;

		private uint BodySize {
			get {
				if (HasShortBodyLength) {
					return BinaryPrimitives.ReadUInt16LittleEndian(Span.Slice(HeaderSize + 5, 2));
				}
				return BinaryPrimitives.ReadUInt32LittleEndian(Span.Slice(HeaderSize + 5, 4));
			}
		}

		private int HeaderChecksumOffset => HeaderSize;
		private int HeaderCrc32Offset => HeaderChecksumOffset + 1;
		private int BodyChecksumOffset => (int)(BodyStart + BodySize + 8);
		private int BodyCrc32Offset => BodyChecksumOffset + 1;
		private bool HasBodyCrc32 => (ulong)BodyCrc32Offset + 4 <= (ulong)Span.Length;

		private byte HeaderChecksum => Span[HeaderChecksumOffset];
		private uint HeaderCrc32 => BinaryPrimitives.ReadUInt32LittleEndian(Span.Slice(HeaderCrc32Offset, 4));
		private byte BodyChecksum => Span[BodyChecksumOffset];
		private uint BodyCrc32 => BinaryPrimitives.ReadUInt32LittleEndian(Span.Slice(BodyCrc32Offset, 4));

		private uint ComputeHeaderCrc32() {
			return Crc32.HashToUInt32(Span.Slice(0, HeaderSize));
		}

		private uint ComputeBodyCrc32() {
			return Crc32.HashToUInt32(Span.Slice(BodyStart, (int)BodySize));
		}

		private static byte ComputeSum(ReadOnlySpan<byte> data) {
			byte checksum = 0;
			for (int i = 0; i < data.Length; i++) {
				checksum += data[i];
			}
			return checksum;
		}

		private byte ComputeBodyChecksum() {
			return ComputeSum(Span.Slice(BodyStart, (int)BodySize));
		}

		private byte ComputeHeaderChecksum() {
			return ComputeSum(Span.Slice(0, HeaderSize));
		}

		public byte FirmwareChipId => GetFirmwareChipId();
		public string FirmwareVersionString => GetFirmwareVersionString();
		public string Signature => ReadStringSignature();

		public bool IsChecksumValid =>
			HeaderChecksum == ComputeHeaderChecksum()
			&& HeaderCrc32 == ComputeHeaderCrc32()
			&& BodyChecksum == ComputeBodyChecksum()
			&& (!HasBodyCrc32 || BodyCrc32 == ComputeBodyCrc32());

		public static uint? ExpectedDeviceIdForChipType(byte chipId) => (AsmFirmwareChipType)chipId switch {
			AsmFirmwareChipType.Asm2142 => AsmDevice.PID_2142,
			AsmFirmwareChipType.Asm3142 => AsmDevice.PID_3142,
			AsmFirmwareChipType.Asm3242 => AsmDevice.PID_3242,
			_ => null
		};

		public bool MatchesDeviceId(uint deviceId) {
			uint? expected = ExpectedDeviceIdForChipType(FirmwareChipId);
			return expected.HasValue && expected.Value == deviceId;
		}

		public void PrintInfo(AsmDevice? dev, TextWriter os) {
			os.WriteLine("==== File Info ====");
			os.WriteLine($"File: {filePath}");

			var compHeaderChecksum = ComputeHeaderChecksum();
			var compHeaderCrc32 = ComputeHeaderCrc32();
			var compBodyChecksum = ComputeBodyChecksum();
			var compBodyCrc32 = ComputeBodyCrc32();

			os.WriteLine($"File Checksum [header]: 0x{HeaderChecksum:X2} (expected: 0x{compHeaderChecksum:X2})");
			os.WriteLine($"File CRC32    [header]: 0x{HeaderCrc32:X8} (expected: 0x{compHeaderCrc32:X8})");
			os.WriteLine($"File Checksum   [body]: 0x{BodyChecksum:X2} (expected: 0x{compBodyChecksum:X2})");
			if (HasBodyCrc32) {
				os.WriteLine($"File CRC32      [body]: 0x{BodyCrc32:X8} (expected: 0x{compBodyCrc32:X8})");
			}

			bool checksumOk = HeaderChecksum == compHeaderChecksum
				&& HeaderCrc32 == compHeaderCrc32
				&& BodyChecksum == compBodyChecksum
				&& (!HasBodyCrc32 || BodyCrc32 == compBodyCrc32);

			if (!checksumOk) {
				os.WriteLine("!! WARNING: Checksum Mismatch");
			} else {
				os.WriteLine("Checksum OK");
			}

			os.WriteLine($"Signature: " + ReadStringSignature());
			os.WriteLine($"FW Version: " + GetFirmwareVersionString());
			os.WriteLine($"FW Name: " + GetFirmwareName());
			byte fwChipId = GetFirmwareChipId();
			var fwChipName = (AsmFirmwareChipType)fwChipId switch {
				AsmFirmwareChipType.Asm2142 => "ASM2142",
				AsmFirmwareChipType.Asm3142 => "ASM3142",
				AsmFirmwareChipType.Asm3242 => "ASM3242",
				_ => "Unknown"
			};
			os.WriteLine($"Footer: " + ReadFooterSignature());

			os.WriteLine($"Chip: 0x{fwChipId:X2}: {fwChipName}");

			if (dev != null) {
				var chipRev0 = dev.ReadMemory(0x150B2)?[0];
				var chipRev1 = dev.ReadMemory(0xF38C)?[0];

				if (chipRev0 != null || chipRev1 != null) {
					os.WriteLine("==== Actual Chip Info ====");
					if (chipRev0 != null) {
						os.WriteLine($"Chip Rev0: 0x{chipRev0:X2}");
					}
					if (chipRev1 != null) {
						os.WriteLine($"Chip Rev1: 0x{chipRev1:X2}");
					}
				}
			}
		}

		public void Dispose() {
			mf.Dispose();
		}
	}
}
