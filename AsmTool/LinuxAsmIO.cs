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
using System.Runtime.InteropServices;

namespace AsmTool
{
	[StructLayout(LayoutKind.Sequential)]
	public struct NativePciDeviceEntry
	{
		public uint Domain;
		public uint Bus;
		public uint Device;
		public uint Function;
		public ushort VendorId;
		public ushort DeviceId;
	}

	public class LinuxNativeIO
	{
		[DllImport("libAsmIoLinux")]
		public static extern uint LoadAsmIODriver();

		[DllImport("libAsmIoLinux")]
		public static extern uint UnloadAsmIODriver();

		[DllImport("libAsmIoLinux")]
		public static extern int PCI_Enumerate_Devices([Out] NativePciDeviceEntry[]? entries, uint maxEntries);

		[DllImport("libAsmIoLinux")]
		public static extern byte PCI_Read_BYTE(uint domain, uint busNumber, uint deviceNumber, uint functionNumber, uint offset);

		[DllImport("libAsmIoLinux")]
		public static extern int PCI_Write_BYTE(uint domain, uint busNumber, uint deviceNumber, uint functionNumber, uint offset, byte value);

		[DllImport("libAsmIoLinux")]
		public static extern uint PCI_Read_DWORD(uint domain, uint busNumber, uint deviceNumber, uint functionNumber, uint offset);

		[DllImport("libAsmIoLinux")]
		public static extern int PCI_Write_DWORD(uint domain, uint busNumber, uint deviceNumber, uint functionNumber, uint offset, uint value);

		[DllImport("libAsmIoLinux")]
		public static extern int Wait_Read_Ready(uint domain, uint busNumber, uint deviceNumber, uint functionNumber);

		[DllImport("libAsmIoLinux")]
		public static extern int Wait_Write_Ready(uint domain, uint busNumber, uint deviceNumber, uint functionNumber);

		[DllImport("libAsmIoLinux")]
		public static extern int ReadCMD(uint domain, uint busNumber, uint deviceNumber, uint functionNumber, IntPtr pBuf);

		[DllImport("libAsmIoLinux")]
		public static extern int WriteCmdALL(uint domain, uint busNumber, uint deviceNumber, uint functionNumber, uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2, uint cmd_dat0, uint cmd_dat1, uint cmd_dat2);
	}

	public class LinuxAsmIO : IAsmIO
	{
		public uint LoadAsmIODriver() {
			return LinuxNativeIO.LoadAsmIODriver();
		}

		public IReadOnlyList<PciDeviceInfo> EnumerateDevices() {
			var entries = new NativePciDeviceEntry[256];
			int count = LinuxNativeIO.PCI_Enumerate_Devices(entries, (uint)entries.Length);
			if (count < 0) {
				throw new InvalidOperationException("Failed to enumerate PCI devices via libpci");
			}
			if (count > entries.Length) {
				entries = new NativePciDeviceEntry[count];
				count = LinuxNativeIO.PCI_Enumerate_Devices(entries, (uint)entries.Length);
				if (count < 0) {
					throw new InvalidOperationException("Failed to enumerate PCI devices via libpci");
				}
			}

			int n = Math.Min(count, entries.Length);
			var result = new List<PciDeviceInfo>(n);
			for (int i = 0; i < n; i++) {
				var e = entries[i];
				result.Add(new PciDeviceInfo(
					new PCIAddress {
						Domain = e.Domain,
						Bus = e.Bus,
						Device = e.Device,
						Function = e.Function
					},
					e.VendorId,
					e.DeviceId
				));
			}
			return result;
		}

		public uint MapAsmIO(uint address, uint size) {
			throw new NotImplementedException();
		}

		public byte PCI_Read_BYTE(PCIAddress addr, uint offset) {
			return LinuxNativeIO.PCI_Read_BYTE(addr.Domain, addr.Bus, addr.Device, addr.Function, offset);
		}

		public uint PCI_Read_DWORD(PCIAddress addr, uint offset) {
			return LinuxNativeIO.PCI_Read_DWORD(addr.Domain, addr.Bus, addr.Device, addr.Function, offset);
		}

		public bool PCI_Write_DWORD(PCIAddress addr, uint offset, uint value) {
			return LinuxNativeIO.PCI_Write_DWORD(addr.Domain, addr.Bus, addr.Device, addr.Function, offset, value) == 0;
		}

		public bool PCI_Write_BYTE(PCIAddress addr, uint offset, byte value) {
			return LinuxNativeIO.PCI_Write_BYTE(addr.Domain, addr.Bus, addr.Device, addr.Function, offset, value) == 0;
		}

		public bool ReadCMD(PCIAddress addr, IntPtr bufPtr) {
			return LinuxNativeIO.ReadCMD(addr.Domain, addr.Bus, addr.Device, addr.Function, bufPtr) == 0;
		}

		public uint ReadMEM(uint address, uint size, IntPtr bufPtr) {
			throw new NotImplementedException();
		}

		public uint UnloadAsmIODriver() {
			return LinuxNativeIO.UnloadAsmIODriver();
		}

		public uint UnmapAsmIO(uint address, uint size) {
			throw new NotImplementedException();
		}

		public int Wait_Read_Ready(PCIAddress addr) {
			return LinuxNativeIO.Wait_Read_Ready(addr.Domain, addr.Bus, addr.Device, addr.Function);
		}

		public int Wait_Write_Ready(PCIAddress addr) {
			return LinuxNativeIO.Wait_Write_Ready(addr.Domain, addr.Bus, addr.Device, addr.Function);
		}

		public bool WriteCmdALL(PCIAddress addr, uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2, uint cmd_dat0, uint cmd_dat1, uint cmd_dat2) {
			return LinuxNativeIO.WriteCmdALL(addr.Domain, addr.Bus, addr.Device, addr.Function, cmd_reg_byte0, cmd_reg_byte1, cmd_reg_byte2, cmd_dat0, cmd_dat1, cmd_dat2) == 0;
		}
	}
}
