#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
using System;
using System.IO;

namespace AsmTool
{
	public class Program
	{
		private static void PrintUsage(TextWriter output) {
			output.WriteLine("Usage: AsmTool <command> [args]");
			output.WriteLine();
			output.WriteLine("Options:");
			output.WriteLine("  -h, --help  Show this help message");
			output.WriteLine();
			output.WriteLine("Commands:");
			output.WriteLine("  flash_read [output.bin]                    Dump SPI flash firmware (default: dump.bin)");
			output.WriteLine("  mem_read [output.bin]                      Dump 8051 RAM (default: mem.bin)");
			output.WriteLine("  fw_info <firmware.bin>                     Display firmware info (and chip rev if available)");
			output.WriteLine("  fw_set_type <firmware.bin> <2142|3142|3242> [output.bin]");
			output.WriteLine("                                             Patch firmware chip type and update checksums/CRC-32s");
		}

		private static bool TryParseChipType(string value, out AsmFirmwareChipType chipType) {
			switch (value) {
				case "2142":
					chipType = AsmFirmwareChipType.Asm2142;
					return true;
				case "3142":
					chipType = AsmFirmwareChipType.Asm3142;
					return true;
				case "3242":
					chipType = AsmFirmwareChipType.Asm3242;
					return true;
				default:
					chipType = default;
					return false;
			}
		}

		private static int WithDriver(TextWriter stdout, TextWriter stderr, Func<IAsmIO, int> action) {
			IAsmIO io = AsmIOFactory.GetAsmIO();
			stdout.WriteLine("Unloading ASM Driver...");
			io.UnloadAsmIODriver();
			stdout.WriteLine("Loading ASM Driver...");
			if (io.LoadAsmIODriver() != 1) {
				stderr.WriteLine("Failed to load ASM IO Driver");
				return 1;
			}
			try {
				return action(io);
			} finally {
				io.UnloadAsmIODriver();
			}
		}

		public static int Run(string[] args, TextWriter stdout, TextWriter stderr, bool allowHardwareProbe = true) {
			if (args.Length == 0) {
				PrintUsage(stderr);
				return 1;
			}

			if (args[0] is "-h" or "--help") {
				PrintUsage(stdout);
				return 0;
			}

			string command = args[0];
			try {
				switch (command) {
					case "fw_set_type": {
						if (args.Length is < 3 or > 4) {
							stderr.WriteLine("Usage: AsmTool fw_set_type <firmware.bin> <2142|3142|3242> [output.bin]");
							return 1;
						}
						string inputFile = args[1];
						if (!TryParseChipType(args[2], out var newType)) {
							stderr.WriteLine($"Unsupported chip type \"{args[2]}\" (expected 2142, 3142, or 3242)");
							return 1;
						}
						string outputFile = args.Length == 4
							? args[3]
							: Path.Combine(
								Path.GetDirectoryName(inputFile) ?? string.Empty,
								Path.GetFileNameWithoutExtension(inputFile) + "_patched.bin"
							);

						if (!string.Equals(Path.GetFullPath(inputFile), Path.GetFullPath(outputFile), StringComparison.Ordinal)) {
							File.Copy(inputFile, outputFile, true);
						}

						using var fw = new AsmFirmware(outputFile, writable: true);
						stdout.WriteLine($"Setting {newType} -> {outputFile}");
						fw.SetChipType(newType);
						return 0;
					}

					case "fw_info": {
						if (args.Length != 2) {
							stderr.WriteLine("Usage: AsmTool fw_info <firmware.bin>");
							return 1;
						}
						using var fw = new AsmFirmware(args[1]);
						if (!allowHardwareProbe || !Environment.IsPrivilegedProcess) {
							fw.PrintInfo(null, stdout);
							return 0;
						}

						IAsmIO? io = null;
						bool driverLoaded = false;
						try {
							io = AsmIOFactory.GetAsmIO();
							io.UnloadAsmIODriver();
							driverLoaded = io.LoadAsmIODriver() == 1;
							AsmDevice? dev = (driverLoaded && AsmDevice.FindSupportedDevices(io).Count > 0)
								? new AsmDevice(io)
								: null;
							fw.PrintInfo(dev, stdout);
							return 0;
						} catch (DllNotFoundException) {
							fw.PrintInfo(null, stdout);
							return 0;
						} finally {
							if (driverLoaded && io != null) {
								io.UnloadAsmIODriver();
							}
						}
					}

					case "mem_read": {
						if (args.Length > 2) {
							stderr.WriteLine("Usage: AsmTool mem_read [output.bin]");
							return 1;
						}
						string outputFile = args.Length == 2 ? args[1] : "mem.bin";
						return WithDriver(stdout, stderr, io => {
							var dev = new AsmDevice(io);
							stdout.WriteLine($"Dumping memory to {outputFile}...");
							return dev.DumpMemory(outputFile) ? 0 : 1;
						});
					}

					case "flash_read": {
						if (args.Length > 2) {
							stderr.WriteLine("Usage: AsmTool flash_read [output.bin]");
							return 1;
						}
						string outputFile = args.Length == 2 ? args[1] : "dump.bin";
						return WithDriver(stdout, stderr, io => {
							var dev = new AsmDevice(io);
							stdout.WriteLine($"Dumping firmware to {outputFile}...");
							return dev.DumpFirmware(outputFile) ? 0 : 1;
						});
					}

					default:
						stderr.WriteLine($"Unknown command: {command}");
						PrintUsage(stderr);
						return 1;
				}
			} catch (Exception ex) {
				stderr.WriteLine($"Error: {ex.Message}");
				return 1;
			}
		}

		public static int Main(string[] args) {
			return Run(args, Console.Out, Console.Error);
		}
	}
}
