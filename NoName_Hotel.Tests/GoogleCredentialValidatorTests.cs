using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using NoName_Hotel.Application.Services.AuthServices;
using NoName_Hotel.Infrastructure.Authentication;
using Xunit;

namespace NoName_Hotel.Tests;

public sealed class GoogleCredentialValidatorTests
{
    [Theory]
    [InlineData("not-a-token")]
    [InlineData("x.y.z")]
    [InlineData("")]
    public async Task Production_adapter_rejects_malformed_credentials(string token)
    {
        var validator = new GoogleCredentialValidator(Options.Create(new GoogleAuthenticationOptions
        {
            Enabled = true, ClientId = "iges-tests.apps.googleusercontent.com"
        }));
        Assert.Null(await validator.ValidateAsync(token, CancellationToken.None));
    }

    [Fact]
    public async Task Decoding_claims_or_claiming_Google_issuer_does_not_validate_a_forged_token()
    {
        var validator = new GoogleCredentialValidator(Options.Create(new GoogleAuthenticationOptions
        {
            Enabled = true, ClientId = "iges-tests.apps.googleusercontent.com"
        }));
        var header = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes("{\"alg\":\"HS256\",\"typ\":\"JWT\"}"));
        var payload = Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes("{\"iss\":\"https://accounts.google.com\",\"aud\":\"iges-tests.apps.googleusercontent.com\",\"sub\":\"forged\",\"email\":\"admin@gmail.com\",\"email_verified\":true,\"exp\":4102444800}"));
        Assert.Null(await validator.ValidateAsync(header + "." + payload + "." + Base64UrlEncoder.Encode(new byte[32]), CancellationToken.None));
    }
}
