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
	class Program
	{
		static void Main(string[] args) {
			if (args.Length > 0 && args[0] == "fw_set_type") {
				var patchedFile = Path.Combine(
					Path.GetDirectoryName(args[1]) ?? string.Empty,
					Path.GetFileNameWithoutExtension(args[1]) + "_patched.bin"
				);
				File.Copy(args[1], patchedFile, true);
				using var fw = new AsmFirmware(patchedFile, writable: true);
				var newType = args[2] == "2142"
					? AsmFirmwareChipType.Asm2142
					: AsmFirmwareChipType.Asm3142;
				Console.WriteLine($"Setting {newType}");
				fw.SetChipType(newType);
				return;
			}

			if (args.Length > 0 && args[0] == "fw_info") {
				using var fw = new AsmFirmware(args[1]);
				if (!Environment.IsPrivilegedProcess) {
					fw.PrintInfo(null, Console.Out);
					return;
				}
				IAsmIO? fwIo = null;
				bool loaded = false;
				try {
					fwIo = AsmIOFactory.GetAsmIO();
					fwIo.UnloadAsmIODriver();
					loaded = fwIo.LoadAsmIODriver() == 1;
					AsmDevice? fwDev = (loaded && AsmDevice.FindSupportedDevices(fwIo).Count > 0)
						? new AsmDevice(fwIo)
						: null;
					fw.PrintInfo(fwDev, Console.Out);
				} catch (DllNotFoundException) {
					fw.PrintInfo(null, Console.Out);
				} finally {
					if (loaded && fwIo != null) {
						fwIo.UnloadAsmIODriver();
					}
				}
				return;
			}

			IAsmIO io = AsmIOFactory.GetAsmIO();

			Console.WriteLine("Unloading ASM Driver...");
			io.UnloadAsmIODriver();
			Console.WriteLine("Loading ASM Driver...");
			if(io.LoadAsmIODriver() != 1) {
				Console.Error.WriteLine("Failed to load ASM IO Driver");
				return;
			}

			AsmDevice dev = new AsmDevice(io);

			if (args.Length > 0) {
				switch (args[0]) {
					case "mem_read":
						dev.DumpMemory();
						break;
					case "flash_read":
					default:
						Console.WriteLine("Dumping firmware...");
						dev.DumpFirmware("dump.bin");
						break;
				}
			}

			io.UnloadAsmIODriver();
		}
	}
}
