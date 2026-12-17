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
	public struct PCIAddress
	{
		public uint Domain;
		public uint Bus;
		public uint Device;
		public uint Function;

		public override readonly string ToString() =>
			$"{Domain:X4}:{Bus:X2}:{Device:X2}.{Function:X}";
	}

	public readonly record struct PciDeviceInfo(PCIAddress Address, ushort VendorId, ushort DeviceId);
}
