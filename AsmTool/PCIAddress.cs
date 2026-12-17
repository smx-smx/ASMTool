#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
using System.Globalization;

namespace AsmTool
{
	public struct PCIAddress
	{
		public uint Domain;
		public uint Bus;
		public uint Device;
		public uint Function;

		public static bool TryParse(string? text, out PCIAddress addr) {
			addr = default;
			if (string.IsNullOrWhiteSpace(text)) {
				return false;
			}

			string[] colonParts = text.Trim().Split(':');
			string domainPart;
			string busPart;
			string devFuncPart;

			if (colonParts.Length == 2) {
				domainPart = "0";
				busPart = colonParts[0];
				devFuncPart = colonParts[1];
			} else if (colonParts.Length == 3) {
				domainPart = colonParts[0];
				busPart = colonParts[1];
				devFuncPart = colonParts[2];
			} else {
				return false;
			}

			string[] dotParts = devFuncPart.Split('.');
			if (dotParts.Length != 2) {
				return false;
			}

			if (!uint.TryParse(domainPart, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint domain) ||
				!uint.TryParse(busPart, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint bus) ||
				!uint.TryParse(dotParts[0], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint dev) ||
				!uint.TryParse(dotParts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint func)) {
				return false;
			}

			if (bus > 0xFF || dev > 0x1F || func > 0x7) {
				return false;
			}

			addr = new PCIAddress {
				Domain = domain,
				Bus = bus,
				Device = dev,
				Function = func
			};
			return true;
		}

		public override readonly string ToString() =>
			$"{Domain:X4}:{Bus:X2}:{Device:X2}.{Function:X}";
	}

	public readonly record struct PciDeviceInfo(PCIAddress Address, ushort VendorId, ushort DeviceId);
}
