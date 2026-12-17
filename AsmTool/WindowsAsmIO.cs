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
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;

namespace AsmTool
{
	[StructLayout(LayoutKind.Sequential)]
	public struct AsmIOPacket
	{
		/*  0 */ public UInt32 Bus;
		/*  4 */ public UInt32 Device;
		/*  8 */ public UInt32 Function;
		/* 12 */ public UInt32 Data1;
		/* 16 */ public UInt32 Data2;
		[MarshalAs(UnmanagedType.ByValArray, SizeConst = 24)]
		/* 20 */ public byte[] Unknown;
	}

	public class AsmIODll
	{
		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_LoadAsmIODriver@0", ExactSpelling = true)]
		public static extern UInt32 LoadAsmIODriver();

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_UnloadAsmIODriver@0", ExactSpelling = true)]
		public static extern UInt32 UnloadAsmIODriver();

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_ReadMEM@12", ExactSpelling = true)]
		public static extern UInt32 ReadMEM(UInt32 address, UInt32 size, IntPtr bufPtr);

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_PCI_Read_BYTE@16", ExactSpelling = true)]
		public static extern byte PCI_Read_BYTE(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber, UInt32 offset);
		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_PCI_Write_Byte@20", ExactSpelling = true)]
		public static extern byte PCI_Write_BYTE(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber, UInt32 offset, UInt32 value);

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_PCI_Read_DWORD@16", ExactSpelling = true)]
		public static extern UInt32 PCI_Read_DWORD(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber, UInt32 offset);

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_PCI_Write_DWORD@20", ExactSpelling = true)]
		public static extern UInt32 PCI_Write_DWORD(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber, UInt32 offset, UInt32 value);


		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_ReadCMD@16", ExactSpelling = true)]
		public static extern UInt32 ReadCMD(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber, IntPtr bufPtr);

		/// <summary>
		/// 
		/// </summary>
		/// <param name="busNumber">PCI Bus number</param>
		/// <param name="deviceNumber">PCI Device number</param>
		/// <param name="functionNumber">PCI Function number</param>
		/// <param name="cmd_reg_byte0">Byte0 of internal register (low byte - selects function?)</param>
		/// <param name="cmd_reg_byte1">Byte1 of internal register (middle byte - selects device?) </param>
		/// <param name="cmd_reg_byte2">Byte2 of internal register (high byte - selects function?)</param>
		/// <param name="cmd_dat0">Data to write to the internal register</param>
		/// <param name="cmd_dat1">Extra data</param>
		/// <param name="cmd_dat2">Extra data<param>
		/// <returns></returns>
		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_WriteCmdALL@36", ExactSpelling = true)]
		public static extern UInt32 WriteCmdALL(
			/* a0 */ UInt32 busNumber, //ioctl arg 0
			/* a1 */ UInt32 deviceNumber, //ioctl arg 1
			/* a2 */ UInt32 functionNumber, //ioctl arg 2
			
			// ioctl arg3, arg4 are reserved for computation of the internal register

			/* a3 */ UInt32 cmd_reg_byte0, //ioctl arg 5
			/* a4 */ UInt32 cmd_reg_byte1, //ioctl arg 6
			/* a5 */ UInt32 cmd_reg_byte2, //ioctl arg 7, also word size
			/* a6 */ UInt32 cmd_dat0, //ioctl arg 8
			/* a7 */ UInt32 cmd_dat1, //ioctl arg 9
			/* a8 */ UInt32 cmd_dat2 //ioctl arg 10
		);

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_Wait_Write_Ready@12", ExactSpelling = true)]
		public static extern int Wait_Write_Ready(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber);

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_Wait_Read_Ready@12", ExactSpelling = true)]
		public static extern int Wait_Read_Ready(UInt32 busNumber, UInt32 deviceNumber, UInt32 functionNumber);


		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_MapAsmIO@8", ExactSpelling = true)]
		public static extern UInt32 MapAsmIO(UInt32 address, UInt32 size);

		[DllImport("asmiodll", CallingConvention = CallingConvention.StdCall, EntryPoint = "_UnmapAsmIO@8", ExactSpelling = true)]
		public static extern UInt32 UnmapAsmIO(UInt32 address, UInt32 size);
	}

	public class WindowsAsmIO : IAsmIO
	{
		private static void EnsureDomainZero(PCIAddress addr) {
			if (addr.Domain != 0) {
				throw new NotSupportedException($"Non-zero PCI domain ({addr.Domain:X4}) is not supported by asmiodll");
			}
		}

		public IReadOnlyList<PciDeviceInfo> EnumerateDevices() {
			var devices = new List<PciDeviceInfo>();
			for (uint bus = 0; bus < 256; bus++) {
				for (uint dev = 0; dev < 32; dev++) {
					uint ident0 = AsmIODll.PCI_Read_DWORD(bus, dev, 0, 0);
					if (ident0 == 0xFFFFFFFF) {
						continue;
					}
					devices.Add(new PciDeviceInfo(
						new PCIAddress { Domain = 0, Bus = bus, Device = dev, Function = 0 },
						(ushort)(ident0 & 0xFFFF),
						(ushort)((ident0 >> 16) & 0xFFFF)
					));

					byte headerType = AsmIODll.PCI_Read_BYTE(bus, dev, 0, 0x0E);
					if ((headerType & 0x80) == 0) {
						continue;
					}

					for (uint func = 1; func < 8; func++) {
						uint ident = AsmIODll.PCI_Read_DWORD(bus, dev, func, 0);
						if (ident == 0xFFFFFFFF) {
							continue;
						}
						devices.Add(new PciDeviceInfo(
							new PCIAddress { Domain = 0, Bus = bus, Device = dev, Function = func },
							(ushort)(ident & 0xFFFF),
							(ushort)((ident >> 16) & 0xFFFF)
						));
					}
				}
			}
			return devices;
		}

		public uint LoadAsmIODriver() => AsmIODll.LoadAsmIODriver();
		public uint MapAsmIO(uint address, uint size) => AsmIODll.MapAsmIO(address, size);
		public byte PCI_Read_BYTE(PCIAddress addr, uint offset) { EnsureDomainZero(addr); return AsmIODll.PCI_Read_BYTE(addr.Bus, addr.Device, addr.Function, offset); }
		public uint PCI_Read_DWORD(PCIAddress addr, uint offset) { EnsureDomainZero(addr); return AsmIODll.PCI_Read_DWORD(addr.Bus, addr.Device, addr.Function, offset); }
		public bool PCI_Write_DWORD(PCIAddress addr, uint offset, uint value) { EnsureDomainZero(addr); return AsmIODll.PCI_Write_DWORD(addr.Bus, addr.Device, addr.Function, offset, value) != 0; }
		public bool PCI_Write_BYTE(PCIAddress addr, uint offset, byte value) { EnsureDomainZero(addr); return AsmIODll.PCI_Write_BYTE(addr.Bus, addr.Device, addr.Function, offset, value) != 0; }

		public bool ReadCMD(PCIAddress addr, IntPtr bufPtr) { EnsureDomainZero(addr); return AsmIODll.ReadCMD(addr.Bus, addr.Device, addr.Function, bufPtr) != 0; }
		public uint ReadMEM(uint address, uint size, IntPtr bufPtr) => AsmIODll.ReadMEM(address, size, bufPtr);
		public uint UnloadAsmIODriver() => AsmIODll.UnloadAsmIODriver();
		public uint UnmapAsmIO(uint address, uint size) => AsmIODll.UnmapAsmIO(address, size);
		public int Wait_Read_Ready(PCIAddress addr) { EnsureDomainZero(addr); return AsmIODll.Wait_Read_Ready(addr.Bus, addr.Device, addr.Function); }
		public int Wait_Write_Ready(PCIAddress addr) { EnsureDomainZero(addr); return AsmIODll.Wait_Write_Ready(addr.Bus, addr.Device, addr.Function); }
		public bool WriteCmdALL(PCIAddress addr, uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2, uint cmd_dat0, uint cmd_dat1, uint cmd_dat2) {
			EnsureDomainZero(addr);
			return AsmIODll.WriteCmdALL(
				addr.Bus, addr.Device, addr.Function,
				cmd_reg_byte0, cmd_reg_byte1, cmd_reg_byte2,
				cmd_dat0, cmd_dat1, cmd_dat2
			) != 0;
		}
	}
}
