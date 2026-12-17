using Tufty.Core;
using Tufty.UI;

namespace Tufty.UI.Tests;

public class ParityTests
{
    [Theory]
    [InlineData("zh-Hans")]
    [InlineData("en")]
    [InlineData("ko")]
    public void StartupDetailsDistinguishPolicyFromUserChoice(string language)
    {
        Text.Use(language);
        try
        {
            Assert.True(LoginState.PolicyOn.Enabled());
            Assert.False(LoginState.PolicyOff.Enabled());
            Assert.False(LoginState.NeedsApproval.Enabled());
            Assert.Contains("Tufty", LoginState.NeedsApproval.Detail());
            Assert.NotEqual(LoginState.PolicyOff.Detail(), LoginState.NeedsApproval.Detail());
            Assert.NotEqual(LoginState.Unavailable.Detail(), LoginState.Off.Detail());
            Assert.DoesNotContain("Mac", LoginState.On.Detail());
        }
        finally { Text.Use("zh-Hans"); }
    }
}
