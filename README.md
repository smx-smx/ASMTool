# ASMTool
Firmware dumper and various utilities for PCI based ASMedia USB Controllers

It looks like all ICs in the ASM1x4x, ASM2x4x and ASM3x4x family use the same interface and share the same registers, but i only tested this with the ASM2142 Controller that i have in my system.

# Why?
I'm having issues with my ASM2142 controller (lockup with USB 3.1 and large transfers), and i couldn't find a way to dump the current firmware.

The firmware updater can internally read the firmware, but it doesn't offer a way to save it.

# How to use
## Linux
Requires the .NET 8 SDK, a C compiler, and `libpci` development files (`libpci-dev` on Debian/Ubuntu, `pciutils-devel` on Fedora, `sys-apps/pciutils` on Gentoo).

Build with CMake (recommended):
```sh
cmake -B build
cmake --build build
```
The resulting `AsmTool` binary and `libAsmIoLinux.so` will be placed in `build/AsmTool/net8.0/`.

Alternatively, build the native library manually and place it next to the `AsmTool` executable (built with `dotnet build AsmTool/AsmTool.csproj`):
```sh
gcc -shared -fPIC -o libAsmIoLinux.so AsmTool/Linux/AsmIOLinux.c -lpci
```

Run tests with `dotnet test` (or `ctest --test-dir build`). Hardware access commands require root (`sudo`).

## Windows
You'll need `AsmIo.sys` (for 32bit Windows) or `AsmIo64.sys` (for 64bit Windows).

You will also need `asmiodll.dll`. You can find these files if you google `ASM2142 firmware`.
Download the firmware updater and you'll find the files in there.

Place all files next to the ASMTool executable (obtained by building this project)

## Commands
```sh
AsmTool list                                            # List detected ASMedia controllers
AsmTool flash_info                                      # Show running FW version, SPI flash ID, and write-protect state
AsmTool flash_read [output.bin]                         # Dump SPI flash firmware (default: dump.bin)
AsmTool flash_write <firmware.bin> [--force] [--reset]  # Write and verify SPI flash firmware
AsmTool mem_read [output.bin]                           # Dump 8051 RAM (default: mem.bin)
AsmTool fw_info <firmware.bin>                          # Inspect firmware image (and live chip rev if privileged)
AsmTool fw_set_type <firmware.bin> <2142|3142|3242> [output.bin]  # Patch chip type and recompute checksums/CRC-32s
```

Use `-d <[domain:]bus:dev.func>` (e.g. `-d 06:00.0`) to select a specific controller when multiple ASMedia devices are present.

`flash_write` validates the image checksums/CRC-32s and controller chip type before unlocking flash (pass `--force` to override). Always dump a backup with `flash_read` before flashing. Pass `--reset` to soft-reset the 8051 core after writing, or reboot/power-cycle to load the new firmware.

# How to contribute?
You can either extend this program and add new functionality, or

open a new Issue and attach the firmware obtained by running this program, so that other users can update their firmwares or try older versions to see if they work better

# They are custom Intel 8051 cores!
It turns out ASMedia USB controllers are custom Intel 8051 cores, and the firmware file can be disassembled into i8051 assembly

# Security implications
It looks like this interface could be used to flash malicious code onto ASMedia chips, as explained by
https://chefkochblog.wordpress.com/2018/03/19/asmedia-usb-3-x-controller-with-keylogger-and-malware-risks/

The chip performs no signature checks on the code being flashed and, being a PCIe device, could abuse DMA to read and write arbitrary memory
