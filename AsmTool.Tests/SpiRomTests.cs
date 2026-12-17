using Xunit;

namespace AsmTool.Tests
{
	public class SpiRomTests
	{
		[Theory]
		[InlineData((byte)0xC2, (byte)0x20, (byte)0x10, 64 * 1024)]
		[InlineData((byte)0xC2, (byte)0x20, (byte)0x11, 128 * 1024)]
		[InlineData((byte)0xEF, (byte)0x30, (byte)0x12, 256 * 1024)]
		[InlineData((byte)0xEF, (byte)0x40, (byte)0x14, 1024 * 1024)]
		public void FromJedecId_DecodesStandardJedecCapacity(byte fid, byte mid, byte sid, int expectedSize) {
			var rom = SpiRomInfo.FromJedecId(fid, mid, sid);
			Assert.NotNull(rom);
			Assert.Equal(expectedSize, rom!.SizeBytes);
			Assert.Equal(4096, rom.SectorSize);
			Assert.Equal($"{fid:X2}:{mid:X2}:{sid:X2}", rom.IdString);
		}

		[Fact]
		public void FromJedecId_RejectsInvalidIdsAndFallsBackForNonStandardCapacity() {
			Assert.Null(SpiRomInfo.FromJedecId(0x00, 0x00, 0x00));
			Assert.Null(SpiRomInfo.FromJedecId(0xFF, 0xFF, 0xFF));

			var rom = SpiRomInfo.FromJedecId(0xC2, 0x25, 0x34);
			Assert.NotNull(rom);
			Assert.Equal(1024 * 1024, rom!.SizeBytes);
		}

		[Fact]
		public void RomInfoPacking_MatchesProtocolAndClampsLargeCapacity() {
			var rom128k = SpiRomInfo.FromJedecId(0xC2, 0x20, 0x11)!;
			Assert.Equal(0x0160009Fu, rom128k.RomInfo1);
			Assert.Equal(0xC2142020u, rom128k.RomInfo2);

			var rom1m = SpiRomInfo.FromJedecId(0xEF, 0x40, 0x14)!;
			Assert.Equal(1024 * 1024, rom1m.SizeBytes);
			// RomSize4K (256) must be clamped to 0xFF so it does not overflow into SectorEraseCmd (0x20 << 8)
			Assert.Equal(0xEF1420FFu, rom1m.RomInfo2);
		}

		[Fact]
		public void SpecialChipFlags_IdentifySmallPageSlowEraseAndSst() {
			Assert.True(SpiRomInfo.FromJedecId(0xC2, 0x22, 0x11)!.RequiresSmallPageSize);
			Assert.False(SpiRomInfo.FromJedecId(0xC2, 0x20, 0x11)!.RequiresSmallPageSize);
			Assert.True(SpiRomInfo.FromJedecId(0xC8, 0x40, 0x11)!.IsSlowErase);
			Assert.True(SpiRomInfo.FromJedecId(0x68, 0x40, 0x11)!.IsSlowErase);
			Assert.True(SpiRomInfo.FromJedecId(0xBF, 0x49, 0xBF)!.IsSst);
		}
	}
}
