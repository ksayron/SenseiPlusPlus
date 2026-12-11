using System.Text;
using Sensei.Host.Authentication;
using Xunit;

namespace Sensei.Api.IntegrationTests;

public class WorkAuthenticatorPrimitiveTests
{
    // RFC 6238 SHA-1 Appendix B vectors truncated to our six-digit provisioning format.
    [Theory]
    [InlineData(59L, "287082")]
    [InlineData(1111111109L, "081804")]
    [InlineData(1111111111L, "050471")]
    [InlineData(1234567890L, "005924")]
    [InlineData(2000000000L, "279037")]
    [InlineData(20000000000L, "353130")]
    public void AcceptsOnceWithinOneTimeStep(long seconds, string code)
    {
        var secret = Convert.ToBase64String(Encoding.ASCII.GetBytes("12345678901234567890"));
        long counter = seconds / 30;
        Assert.Equal(counter, WorkAuthenticator.Match(secret, code, seconds, -1));
        Assert.Equal(counter, WorkAuthenticator.Match(secret, code, seconds + 30, -1));
        Assert.Equal(-1L, WorkAuthenticator.Match(secret, code, seconds, counter));
        Assert.Equal(-1L, WorkAuthenticator.Match(secret, code, seconds + 60, -1));
        Assert.Equal(-1L, WorkAuthenticator.Match(secret, code + "0", seconds, -1));
    }
    [Theory]
    [InlineData("f","MY")]
    [InlineData("foo","MZXW6")]
    [InlineData("foobar","MZXW6YTBOI")]
    public void ProvisioningSecretUsesUnpaddedBase32(string input,string expected)
        => Assert.Equal(expected, WorkAuthenticator.Base32(Encoding.ASCII.GetBytes(input)));
}
