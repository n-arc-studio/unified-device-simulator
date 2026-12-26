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

public class OmronFINSProtocolTests : TestBase
{
    [Fact]
    public void OmronFINSProtocol_Should_Have_Correct_Properties()
    {
        // Arrange & Act
        var protocol = new OmronFINSProtocol();

        // Assert
        protocol.ProtocolName.Should().Be("OMRON FINS");
        protocol.DefaultPort.Should().Be(9600);
        protocol.IsConnected.Should().BeFalse();
    }
}
