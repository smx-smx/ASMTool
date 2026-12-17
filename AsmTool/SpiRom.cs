#region License
/*
 * Copyright (C) 2026 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
using System;

namespace AsmTool
{
	public sealed record SpiRomInfo(
		byte ManufacturerId,
		byte MemoryType,
		byte CapacityId,
		ushort RomSize4K,
		byte RdidCmd = 0x9F,
		byte RdidDummy = 0x00,
		byte ChipEraseCmd = 0x60,
		byte SectorUnits = 1,
		byte SectorEraseCmd = 0x20,
		byte EraseDelay = 0x14
	)
	{
		public int SectorSize => SectorUnits * 4096;
		public int SizeBytes => RomSize4K * 4096;

		public uint RomInfo1 =>
			(uint)(RdidCmd
				| (RdidDummy << 8)
				| (ChipEraseCmd << 16)
				| (SectorUnits << 24));

		public uint RomInfo2 =>
			(uint)(Math.Min((int)RomSize4K, 0xFF)
				| (SectorEraseCmd << 8)
				| (EraseDelay << 16)
				| (ManufacturerId << 24));

		public bool RequiresSmallPageSize =>
			ManufacturerId == 0xC2 && MemoryType == 0x22 && (CapacityId == 0x10 || CapacityId == 0x11);

		public bool IsSlowErase =>
			(ManufacturerId == 0xC8 && MemoryType == 0x40)
			|| (ManufacturerId == 0x20 && MemoryType == 0x20)
			|| (ManufacturerId == 0x68 && MemoryType == 0x40);

		public bool IsSst => ManufacturerId == 0xBF;

		public string IdString => $"{ManufacturerId:X2}:{MemoryType:X2}:{CapacityId:X2}";

		public static bool IsValidJedecId(byte fid, byte mid, byte sid) {
			return fid != 0x00 && fid != 0xFF;
		}

		public static SpiRomInfo? FromJedecId(byte fid, byte mid, byte sid) {
			if (!IsValidJedecId(fid, mid, sid)) {
				return null;
			}
			// Standard JEDEC capacity byte (0x10 = 64 KB .. 0x18 = 16 MB);
			// fall back to 1 MB (matching ASMedia's default) otherwise.
			ushort romSize4K = (sid >= 0x10 && sid <= 0x18)
				? (ushort)((1 << sid) / 4096)
				: (ushort)256;

			return new SpiRomInfo(fid, mid, sid, romSize4K);
		}
	}
}
