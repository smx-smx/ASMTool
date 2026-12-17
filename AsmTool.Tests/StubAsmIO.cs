namespace AsmTool.Tests
{
	internal sealed class StubAsmIO : IAsmIO
	{
		public Dictionary<(uint Bus, uint Dev, uint Func, uint Offset), uint> PciDwords { get; } = new();

		public static StubAsmIO WithAsm2142(uint bus = 0, uint dev = 0, uint func = 0) {
			var io = new StubAsmIO();
			io.PciDwords[(bus, dev, func, 0x00)] = 0x21421B21u;
			io.PciDwords[(bus, dev, func, 0x10)] = 0xDF800004u;
			return io;
		}

		public uint LoadAsmIODriver() => 1;
		public uint UnloadAsmIODriver() => 1;
		public uint ReadMEM(uint address, uint size, IntPtr bufPtr) => 0;
		public byte PCI_Read_BYTE(uint busNumber, uint deviceNumber, uint functionNumber, uint offset) => 0;
		public bool PCI_Write_BYTE(uint busNumber, uint deviceNumber, uint functionNumber, uint offset, byte value) => true;
		public uint PCI_Read_DWORD(uint busNumber, uint deviceNumber, uint functionNumber, uint offset) =>
			PciDwords.TryGetValue((busNumber, deviceNumber, functionNumber, offset), out uint val) ? val : 0xFFFFFFFFu;
		public bool ReadCMD(uint busNumber, uint deviceNumber, uint functionNumber, IntPtr bufPtr) => true;
		public bool WriteCmdALL(
			uint busNumber, uint deviceNumber, uint functionNumber,
			uint cmd_reg_byte0, uint cmd_reg_byte1, uint cmd_reg_byte2,
			uint cmd_dat0, uint cmd_dat1, uint cmd_dat2
		) => true;
		public int Wait_Write_Ready(uint busNumber, uint deviceNumber, uint functionNumber) => 0;
		public int Wait_Read_Ready(uint busNumber, uint deviceNumber, uint functionNumber) => 0;
		public uint MapAsmIO(uint address, uint size) => 0;
		public uint UnmapAsmIO(uint address, uint size) => 0;
	}
}
