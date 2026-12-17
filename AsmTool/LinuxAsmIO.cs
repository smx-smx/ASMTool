#region License
/*
 * Copyright (C) 2019 Stefano Moioli <smxdev4@gmail.com>
 * This Source Code Form is subject to the terms of the Mozilla Public
 * License, v. 2.0. If a copy of the MPL was not distributed with this
 * file, You can obtain one at http://mozilla.org/MPL/2.0/.
 */
#endregion
using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsmTool
{
	public class LinuxNativeIO
	{
		[DllImport("libAsmIoLinux")]
		public static extern uint LoadAsmIODriver();

		[DllImport("libAsmIoLinux")]
		public static extern uint UnloadAsmIODriver();

		[DllImport("libAsmIoLinux")]
		public static extern byte PCI_Read_BYTE(uint busNumber, uint deviceNumber, uint functionNumber, uint offset);
		[DllImport("libAsmIoLinux")]
		public static extern int PCI_Write_BYTE(uint busNumber, uint deviceNumber, uint functionNumber, uint offset, byte value);

		[DllImport("libAsmIoLinux")]
		public static extern uint PCI_Read_DWORD(uint busNumber, uint deviceNumber, uint functionNumber, uint offset);

		[DllImport("libAsmIoLinux")]
		public static extern int Wait_Read_Ready(uint busNumber, uint deviceNumber, uint functionNumber);

		[DllImport("libAsmIoLinux")]
		public static extern int Wait_Write_Ready(uint busNumber, uint deviceNumber, uint functionNumber);

		[DllImport("libAsmIoLinux")]
		public static extern int ReadCMD(uint busNumber, uint deviceNumber, uint functionNumber, IntPtr pBuf);

		[DllImport("libAsmIoLinux")]
		public static extern int WriteCmdALL(uint busNumber, uint deviceNumber, uint functionNumber, uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2, uint cmd_dat0, uint cmd_dat1, uint cmd_dat2);
	}



	public class LinuxAsmIO : IAsmIO
	{
		public uint LoadAsmIODriver() {
			return LinuxNativeIO.LoadAsmIODriver();
		}

		public uint MapAsmIO(uint address, uint size) {
			throw new NotImplementedException();
		}

		public byte PCI_Read_BYTE(uint busNumber, uint deviceNumber, uint functionNumber, uint offset) {
			return LinuxNativeIO.PCI_Read_BYTE(busNumber, deviceNumber, functionNumber, offset);
		}

		public uint PCI_Read_DWORD(uint busNumber, uint deviceNumber, uint functionNumber, uint offset) {
			return LinuxNativeIO.PCI_Read_DWORD(busNumber, deviceNumber, functionNumber, offset);
		}

		public bool PCI_Write_BYTE(uint busNumber, uint deviceNumber, uint functionNumber, uint offset, byte value) {
			return LinuxNativeIO.PCI_Write_BYTE(busNumber, deviceNumber, functionNumber, offset, value) == 0;
		}

		public bool ReadCMD(uint busNumber, uint deviceNumber, uint functionNumber, IntPtr bufPtr) {
			return LinuxNativeIO.ReadCMD(busNumber, deviceNumber, functionNumber, bufPtr) == 0;
		}

		public uint ReadMEM(uint address, uint size, IntPtr bufPtr) {
			throw new NotImplementedException();
		}

		public uint UnloadAsmIODriver() {
			return LinuxNativeIO.UnloadAsmIODriver();
		}

		public uint UnmapAsmIO(uint address, uint size) {
			// $TODO
			throw new NotImplementedException();
		}

		public int Wait_Read_Ready(uint busNumber, uint deviceNumber, uint functionNumber) {
			return LinuxNativeIO.Wait_Read_Ready(busNumber, deviceNumber, functionNumber);
		}

		public int Wait_Write_Ready(uint busNumber, uint deviceNumber, uint functionNumber) {
			return LinuxNativeIO.Wait_Write_Ready(busNumber, deviceNumber, functionNumber);
		}

		public bool WriteCmdALL(uint busNumber, uint deviceNumber, uint functionNumber, uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2, uint cmd_dat0, uint cmd_dat1, uint cmd_dat2) {
			return LinuxNativeIO.WriteCmdALL(busNumber, deviceNumber, functionNumber, cmd_reg_byte0, cmd_reg_byte1, cmd_reg_byte2, cmd_dat0, cmd_dat1, cmd_dat2) == 0;
		}
	}
}
