namespace AsmTool.Tests
{
	internal sealed class StubAsmIO : IAsmIO
	{
		public List<PciDeviceInfo> Devices { get; } = new();

		public static StubAsmIO WithAsm2142(uint bus = 0, uint dev = 0, uint func = 0) {
			var io = new StubAsmIO();
			io.Devices.Add(new PciDeviceInfo(
				new PCIAddress { Domain = 0, Bus = bus, Device = dev, Function = func },
				0x1B21,
				0x2142
			));
			return io;
		}

		public uint LoadAsmIODriver() => 1;
		public uint UnloadAsmIODriver() => 1;
		public IReadOnlyList<PciDeviceInfo> EnumerateDevices() => Devices;
		public uint ReadMEM(uint address, uint size, IntPtr bufPtr) => 0;
		public byte PCI_Read_BYTE(PCIAddress addr, uint offset) => 0;
		public bool PCI_Write_BYTE(PCIAddress addr, uint offset, byte value) => true;
		public uint PCI_Read_DWORD(PCIAddress addr, uint offset) => offset == 0x10 ? 0xDF800004u : 0xFFFFFFFFu;
		public bool ReadCMD(PCIAddress addr, IntPtr bufPtr) => true;
		public bool WriteCmdALL(
			PCIAddress addr,
			uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2,
			uint cmd_dat0, uint cmd_dat1, uint cmd_dat2
		) => true;
		public int Wait_Write_Ready(PCIAddress addr) => 0;
		public int Wait_Read_Ready(PCIAddress addr) => 0;
		public uint MapAsmIO(uint address, uint size) => 0;
		public uint UnmapAsmIO(uint address, uint size) => 0;
	}
}
