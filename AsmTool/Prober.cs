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
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace AsmTool
{
	public class Prober
	{
		public const uint VID_ASMEDIA = 0x1B21;

		const uint PCI_BUS_MAX = 256; // 2 ** 8
		const uint PCI_DEV_MAX = 32; //2 ** 5
		const uint PCI_FUNC_MAX = 8; //2 ** 3

		private readonly IAsmIO io;

		public Prober(IAsmIO io) {
			this.io = io;
		}


		public bool FindByProduct(UInt32 pid, out PCIAddress addr) {
			return FindByVendorProduct(VID_ASMEDIA, pid, out addr);
		}

		public bool FindByVendorProduct(UInt32 vid, UInt32 pid, out PCIAddress addr) {
			for(uint i=0; i<PCI_BUS_MAX; i++) {
				for(uint j=0; j<PCI_DEV_MAX; j++) {
					for(uint k=0; k<PCI_FUNC_MAX; k++) {
						uint ident = io.PCI_Read_DWORD(i, j, k, 0);
						Console.WriteLine($"bus:{i:X}, dev:{j:X}, func:{k:X} => {ident:X8}");
						if (ident == 0xFFFFFFFF) {
							continue;
						}
						uint dev_pid = (ident >> 16) & 0xFFFF;
						uint dev_vid = (ident & 0xFFFF);
						Console.WriteLine($"[bus:{i:X}, dev:{j:X}, func:{k:X}] {dev_vid:X4}:{dev_pid:X4}");

						if(dev_vid == vid && dev_pid == pid) {
							addr = new PCIAddress() {
								Bus = i,
								Device = j,
								Function = k
							};
							return true;
						}
					}
				}
			}
			addr = new PCIAddress() {
				Bus = uint.MaxValue,
				Device = uint.MaxValue,
				Function = uint.MaxValue
			};
			return false;
		}
	}
}
