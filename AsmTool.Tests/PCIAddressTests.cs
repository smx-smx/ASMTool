using Xunit;

namespace AsmTool.Tests
{
	public class PCIAddressTests
	{
		[Theory]
		[InlineData("06:00.0", 0u, 0x06u, 0x00u, 0u, "0000:06:00.0")]
		[InlineData("0000:06:00.0", 0u, 0x06u, 0x00u, 0u, "0000:06:00.0")]
		[InlineData("0001:ab:1f.7", 1u, 0xABu, 0x1Fu, 7u, "0001:AB:1F.7")]
		public void TryParse_ValidAddresses_Succeeds(
			string input, uint domain, uint bus, uint dev, uint func, string formatted
		) {
			Assert.True(PCIAddress.TryParse(input, out var addr));
			Assert.Equal((domain, bus, dev, func), (addr.Domain, addr.Bus, addr.Device, addr.Function));
			Assert.Equal(formatted, addr.ToString());
		}

		[Theory]
		[InlineData(null)]
		[InlineData("")]
		[InlineData("06:00")]
		[InlineData("100:00.0")]
		[InlineData("06:20.0")]
		[InlineData("06:00.8")]
		[InlineData("not-a-pci-addr")]
		public void TryParse_InvalidAddresses_ReturnsFalse(string? input) {
			Assert.False(PCIAddress.TryParse(input, out _));
		}
	}
}
