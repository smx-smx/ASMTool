using Xunit;

namespace AsmTool.Tests
{
	public class PCIBarTests
	{
		[Fact]
		public void MemoryBar64_DecodesCorrectly() {
			var bar = new PCIBar(0xDF800004u);

			Assert.Equal(0, bar.MemorySpace);
			Assert.Equal(MemoryType.Base64, bar.Type);
			Assert.False(bar.IsPrefetchable);
			Assert.Equal(0xDF800000u, bar.BaseAddress);
		}

		[Fact]
		public void MemoryBar32Prefetchable_DecodesCorrectly() {
			var bar = new PCIBar(0xFE123458u);

			Assert.Equal(0, bar.MemorySpace);
			Assert.Equal(MemoryType.Base32, bar.Type);
			Assert.True(bar.IsPrefetchable);
			Assert.Equal(0xFE123450u, bar.BaseAddress);
		}

		[Fact]
		public void IoBar_DecodesCorrectly() {
			var bar = new PCIBar(0x0000D005u);

			Assert.Equal(1, bar.MemorySpace);
			Assert.Equal(0x0000D004u, bar.BaseAddress);
		}
	}
}
