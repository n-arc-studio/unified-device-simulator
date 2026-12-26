using System.Net.Sockets;
using System.Text;
using FluentAssertions;
using Microsoft.Extensions.Logging;
using Moq;
using UnifiedDeviceSimulator.Core;
using UnifiedDeviceSimulator.Protocols.Mitsubishi;
using UnifiedDeviceSimulator.Protocols.Omron;
using UnifiedDeviceSimulator.Simulators;
using Xunit;

namespace UnifiedDeviceSimulator.Tests;

public class DeviceAddressTests : TestBase
{
    [Fact]
    public void DeviceAddress_Should_Initialize_Properties()
    {
        // Arrange & Act
        var address = new DeviceAddress("D", 100, 5);

        // Assert
        address.DeviceType.Should().Be("D");
        address.Address.Should().Be(100);
        address.Size.Should().Be(5);
    }

    [Fact]
    public void DeviceAddress_ToString_Should_Return_Formatted_String()
    {
        // Arrange
        var address = new DeviceAddress("D", 100, 1);

        // Act
        var result = address.ToString();

        // Assert
        result.Should().Be("D100");
    }
}
