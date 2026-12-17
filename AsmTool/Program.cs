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
using System.IO;

namespace AsmTool
{
	public class Program
	{
		private static void PrintUsage(TextWriter output) {
			output.WriteLine("Usage: AsmTool [options] <command> [args]");
			output.WriteLine();
			output.WriteLine("Options:");
			output.WriteLine("  -d, --device <[domain:]bus:dev.func>  Select a specific PCI device");
			output.WriteLine("  -f, --force                           Skip firmware checksum and chip-type checks (flash_write)");
			output.WriteLine("  --reset                               Soft-reset the controller 8051 after flashing (flash_write)");
			output.WriteLine("  -h, --help                            Show this help message");
			output.WriteLine();
			output.WriteLine("Commands:");
			output.WriteLine("  list                                       List detected ASMedia controllers");
			output.WriteLine("  flash_info                                 Display detected SPI flash and running firmware info");
			output.WriteLine("  flash_read [output.bin]                    Dump SPI flash firmware (default: dump.bin)");
			output.WriteLine("  flash_write <firmware.bin> [--force] [--reset]");
			output.WriteLine("                                             Write and verify SPI flash firmware");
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

		private static AsmDevice OpenDevice(IAsmIO io, PCIAddress? selectedDevice) {
			return selectedDevice.HasValue
				? new AsmDevice(io, selectedDevice.Value)
				: new AsmDevice(io);
		}

		public static int Run(string[] args, TextWriter stdout, TextWriter stderr, bool allowHardwareProbe = true) {
			PCIAddress? selectedDevice = null;
			bool force = false;
			bool resetAfterFlash = false;
			var positional = new List<string>();

			for (int i = 0; i < args.Length; i++) {
				string arg = args[i];
				if (arg is "-h" or "--help") {
					PrintUsage(stdout);
					return 0;
				}
				if (arg is "-f" or "--force") {
					force = true;
					continue;
				}
				if (arg == "--reset") {
					resetAfterFlash = true;
					continue;
				}
				if (arg is "-d" or "--device") {
					if (i + 1 >= args.Length) {
						stderr.WriteLine($"Option {arg} requires a PCI address (<[domain:]bus:dev.func>)");
						return 1;
					}
					string addrText = args[++i];
					if (!PCIAddress.TryParse(addrText, out var parsed)) {
						stderr.WriteLine($"Invalid PCI address: \"{addrText}\" (expected [domain:]bus:dev.func)");
						return 1;
					}
					selectedDevice = parsed;
					continue;
				}
				if (arg.StartsWith("--device=", StringComparison.Ordinal)) {
					string addrText = arg["--device=".Length..];
					if (!PCIAddress.TryParse(addrText, out var parsed)) {
						stderr.WriteLine($"Invalid PCI address: \"{addrText}\" (expected [domain:]bus:dev.func)");
						return 1;
					}
					selectedDevice = parsed;
					continue;
				}
				if (arg.StartsWith('-')) {
					stderr.WriteLine($"Unknown option: {arg}");
					PrintUsage(stderr);
					return 1;
				}
				positional.Add(arg);
			}

			if (positional.Count == 0) {
				PrintUsage(stderr);
				return 1;
			}

			string command = positional[0];
			if (force && command != "flash_write") {
				stderr.WriteLine("Option --force is only supported with flash_write");
				return 1;
			}
			if (resetAfterFlash && command != "flash_write") {
				stderr.WriteLine("Option --reset is only supported with flash_write");
				return 1;
			}
			try {
				switch (command) {
					case "fw_set_type": {
						if (positional.Count is < 3 or > 4) {
							stderr.WriteLine("Usage: AsmTool fw_set_type <firmware.bin> <2142|3142|3242> [output.bin]");
							return 1;
						}
						string inputFile = positional[1];
						if (!TryParseChipType(positional[2], out var newType)) {
							stderr.WriteLine($"Unsupported chip type \"{positional[2]}\" (expected 2142, 3142, or 3242)");
							return 1;
						}
						string outputFile = positional.Count == 4
							? positional[3]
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
						if (positional.Count != 2) {
							stderr.WriteLine("Usage: AsmTool fw_info <firmware.bin>");
							return 1;
						}
						using var fw = new AsmFirmware(positional[1]);
						if (!allowHardwareProbe || (!selectedDevice.HasValue && !Environment.IsPrivilegedProcess)) {
							fw.PrintInfo(null, stdout);
							return 0;
						}

						if (selectedDevice.HasValue) {
							return WithDriver(stdout, stderr, io => {
								var dev = OpenDevice(io, selectedDevice);
								fw.PrintInfo(dev, stdout);
								return 0;
							});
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

					case "list": {
						if (positional.Count != 1) {
							stderr.WriteLine("Usage: AsmTool list");
							return 1;
						}
						return WithDriver(stdout, stderr, io => {
							var devices = AsmDevice.FindSupportedDevices(io);
							if (devices.Count == 0) {
								stdout.WriteLine("No supported ASMedia controllers found.");
								return 0;
							}
							foreach (var d in devices) {
								stdout.WriteLine($"{d.Address}  {d.VendorId:X4}:{d.DeviceId:X4}  {AsmDevice.GetChipName(d.DeviceId)}");
							}
							return 0;
						});
					}

					case "mem_read": {
						if (positional.Count > 2) {
							stderr.WriteLine("Usage: AsmTool mem_read [output.bin]");
							return 1;
						}
						string outputFile = positional.Count == 2 ? positional[1] : "mem.bin";
						return WithDriver(stdout, stderr, io => {
							var dev = OpenDevice(io, selectedDevice);
							stdout.WriteLine($"Dumping memory to {outputFile}...");
							return dev.DumpMemory(outputFile) ? 0 : 1;
						});
					}

					case "flash_info": {
						if (positional.Count != 1) {
							stderr.WriteLine("Usage: AsmTool flash_info");
							return 1;
						}
						return WithDriver(stdout, stderr, io => {
							var dev = OpenDevice(io, selectedDevice);
							string? runningFw = dev.ReadRunningFirmwareVersion();
							if (runningFw != null) {
								stdout.WriteLine($"Running FW: {runningFw}");
							}

							var rom = dev.ProbeSpiRom();
							if (rom == null) {
								stderr.WriteLine("Failed to identify SPI flash chip.");
								return 1;
							}
							stdout.WriteLine($"SPI Flash ID: {rom.IdString}");
							stdout.WriteLine($"Flash Size: {rom.SizeBytes / 1024} KB (sector size: {rom.SectorSize / 1024} KB)");

							byte? sr = dev.ReadSpiStatusRegister();
							if (sr.HasValue) {
								bool wp = (sr.Value & 0x9C) != 0;
								stdout.WriteLine($"Status Register: 0x{sr.Value:X2} (write protect: {(wp ? "enabled" : "disabled")})");
							}
							return 0;
						});
					}

					case "flash_read": {
						if (positional.Count > 2) {
							stderr.WriteLine("Usage: AsmTool flash_read [output.bin]");
							return 1;
						}
						string outputFile = positional.Count == 2 ? positional[1] : "dump.bin";
						return WithDriver(stdout, stderr, io => {
							var dev = OpenDevice(io, selectedDevice);
							stdout.WriteLine($"Dumping firmware to {outputFile}...");
							return dev.DumpFirmware(outputFile) ? 0 : 1;
						});
					}

					case "flash_write": {
						if (positional.Count != 2) {
							stderr.WriteLine("Usage: AsmTool flash_write <firmware.bin> [--force] [--reset]");
							return 1;
						}
						string inputFile = positional[1];
						if (!File.Exists(inputFile)) {
							stderr.WriteLine($"Firmware file not found: {inputFile}");
							return 1;
						}
						if (!force) {
							using var fw = new AsmFirmware(inputFile);
							if (!fw.IsChecksumValid) {
								stderr.WriteLine("Firmware checksum/CRC-32 verification failed (use --force to override).");
								return 1;
							}
						}
						return WithDriver(stdout, stderr, io => {
							var dev = OpenDevice(io, selectedDevice);
							stdout.WriteLine($"Writing firmware from {inputFile}...");
							if (!dev.WriteFirmware(inputFile, force)) {
								return 1;
							}
							if (resetAfterFlash) {
								stdout.WriteLine("Resetting controller 8051 CPU...");
								if (!dev.ResetDevice()) {
									stderr.WriteLine("Controller soft reset failed. Reboot or power cycle to load the new firmware.");
									return 1;
								}
								stdout.WriteLine("Firmware write, verification, and controller reset succeeded.");
							} else {
								stdout.WriteLine("Firmware write and verification succeeded. Reboot or power cycle to load the new firmware.");
							}
							return 0;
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
