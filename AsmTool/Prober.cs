#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
using System;
using System.Collections.Generic;

namespace AsmTool
{
	public class Prober
	{
		public const uint VID_ASMEDIA = 0x1B21;

		private readonly IAsmIO io;

		public Prober(IAsmIO io) {
			this.io = io;
		}

		public IReadOnlyList<PciDeviceInfo> FindByVendor(uint vid, IReadOnlySet<uint>? pids = null) {
			var matches = new List<PciDeviceInfo>();
			foreach (var dev in io.EnumerateDevices()) {
				if (dev.VendorId != vid) {
					continue;
				}
				if (pids == null || pids.Contains(dev.DeviceId)) {
					matches.Add(dev);
				}
			}
			return matches;
		}

		public bool FindByProduct(UInt32 pid, out PCIAddress addr) {
			return FindByVendorProduct(VID_ASMEDIA, pid, out addr);
		}

		public bool FindByVendorProduct(UInt32 vid, UInt32 pid, out PCIAddress addr) {
			foreach (var dev in io.EnumerateDevices()) {
				if (dev.VendorId == vid && dev.DeviceId == pid) {
					addr = dev.Address;
					return true;
				}
			}
			addr = new PCIAddress() {
				Domain = uint.MaxValue,
				Bus = uint.MaxValue,
				Device = uint.MaxValue,
				Function = uint.MaxValue
			};
			return false;
		}
	}
}
