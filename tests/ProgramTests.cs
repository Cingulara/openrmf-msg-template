using System;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Moq;
using NATS.Client.Core;
using NLog;
using openrmf_msg_template;
using openrmf_msg_template.Classes;
using openrmf_msg_template.Data;
using openrmf_msg_template.Models;
using Xunit;

namespace tests;

public class ProgramTests
{
    private static Type ProgramType => typeof(Template).Assembly.GetType("openrmf_msg_template.Program")!;

    [Fact]
    public void SanitizeString_ReplacesKnownTokens()
    {
        var method = ProgramType.GetMethod("SanitizeString", BindingFlags.NonPublic | BindingFlags.Static);

        var result = (string)method!.Invoke(null, new object[] { "MS Windows STIG SCAP Benchmark" })!;

        Assert.Equal("Windows Security Technical Implementation Guide", result);
        Assert.DoesNotContain("SCAP", result);
    }

    [Fact]
    public void SanitizeFilename_RemovesVersionSuffixWhenPresent()
    {
        var method = ProgramType.GetMethod("SanitizeFilename", BindingFlags.NonPublic | BindingFlags.Static);

        var result = (string)method!.Invoke(null, new object[] { "U_MS_Windows_11_STIG_V1R1_Manual-xccdf.xml" })!;

        Assert.Equal("U_MS_Windows_11_STIG", result);
        Assert.DoesNotContain("_V1", result);
    }

    [Fact]
    public void SanitizeFilename_RemovesManualSuffixWhenVersionPatternIsAbsent()
    {
        var method = ProgramType.GetMethod("SanitizeFilename", BindingFlags.NonPublic | BindingFlags.Static);

        var result = (string)method!.Invoke(null, new object[] { "sample_Manual-xccdf.xml" })!;

        Assert.Equal("sample", result);
        Assert.NotEqual("sample_Manual-xccdf.xml", result);
    }

    [Fact]
    public async Task ProcessMessage_RepliesWithCompressedChecklist()
    {
        var repository = new Mock<ITemplateRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetTemplateByTitle("Windows Security Technical Implementation Guide"))
            .ReturnsAsync(new Template { rawChecklist = "<check>\\path\tvalue</check>" });
        var client = new Mock<INatsClient>();
        var message = new NatsMsg<byte[]>("openrmf.template.read", "_INBOX.test", 0, null,
            Encoding.UTF8.GetBytes("MS Windows STIG"), null, default);

        await Program.ProcessMessage(message, client.Object, repository.Object, LogManager.GetCurrentClassLogger());

        client.Verify(c => c.PublishAsync("_INBOX.test",
            It.Is<byte[]>(bytes => Compression.DecompressString(Encoding.UTF8.GetString(bytes)) == "<check>\\\\pathvalue</check>"),
            null, null, null, null, default), Times.Once);
        repository.VerifyAll();
    }

    [Fact]
    public async Task ProcessMessage_WhenNoTemplateMatches_RepliesWithCompressedEmptyString()
    {
        var repository = new Mock<ITemplateRepository>(MockBehavior.Strict);
        repository.Setup(r => r.GetTemplateByTitle("missing")).ReturnsAsync((Template)null);
        repository.Setup(r => r.GetTemplateByExactTitle("missing")).ReturnsAsync((Template)null);
        repository.Setup(r => r.GetTemplateById("missing")).ReturnsAsync((Template)null);
        repository.Setup(r => r.GetTemplateByFilename("missing")).ReturnsAsync((Template)null);
        var client = new Mock<INatsClient>();
        var message = new NatsMsg<byte[]>("openrmf.template.read", "_INBOX.test", 0, null,
            Encoding.UTF8.GetBytes("missing"), null, default);

        await Program.ProcessMessage(message, client.Object, repository.Object, LogManager.GetCurrentClassLogger());

        client.Verify(c => c.PublishAsync("_INBOX.test",
            It.Is<byte[]>(bytes => Compression.DecompressString(Encoding.UTF8.GetString(bytes)) == ""),
            null, null, null, null, default), Times.Once);
        repository.VerifyAll();
    }
}
