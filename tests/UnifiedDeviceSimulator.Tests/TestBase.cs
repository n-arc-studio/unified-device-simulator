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

public class TestBase
{
    public TestBase()
    {
        // Fix console output encoding for test execution.
        // Console を明示的に System.Console と解決する。#32 で UnifiedDeviceSimulator.Console
        // アセンブリ（名前空間 UnifiedDeviceSimulator.Console）を参照したため、無修飾の Console
        // がその名前空間と解釈されて衝突する。
        System.Console.OutputEncoding = Encoding.UTF8;
    }
}
