#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
namespace AsmTool
{
	/// <summary>
	/// byte0 of internal register
	/// </summary>
	public enum ASMIOCommand : uint {
		SpiWriteStart = 0x11,
		SpiInstruction = 0x19,
		SpiSetPageSize = 0x1B,
		SpiWriteSR = 0x1C,
		SpiWriteStartSst = 0x1D,
		SectorWrite = 0x1E,
		SpiWriteEnd = 0x1F,
		Write = 0x23,
		SectorErase = 0x30,
		Read = 0x40,
		// read status register
		ReadSR = 0x4C
	}

	public enum ASMIOFunction : uint {
		Memory = 0x04,
		FirmwareInfo = 0x08,
		Flash = 0x10,
		SpiRomId = 0x20
	}
}