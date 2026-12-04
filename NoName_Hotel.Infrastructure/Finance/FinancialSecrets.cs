using Microsoft.AspNetCore.DataProtection;
using NoName_Hotel.Application.Contracts;

namespace NoName_Hotel.Infrastructure.Finance;

public sealed class FinancialSecrets(IDataProtectionProvider protection) : IFinancialSecrets
{
    private readonly IDataProtector authorization = protection.CreateProtector("IGES.Finance.PaystackTestAuthorization.v1");
    private readonly IDataProtector work = protection.CreateProtector("IGES.Finance.DurableWorkPayload.v1");
    public string ProtectAuthorization(string token) => "dp:v1:" + authorization.Protect(Required(token));
    public string UnprotectAuthorization(string ciphertext) => ciphertext.StartsWith("dp:v1:", StringComparison.Ordinal)
        ? authorization.Unprotect(ciphertext[6..]) : throw new System.Security.Cryptography.CryptographicException("Invalid protected authorization format.");
    public string ProtectWorkPayload(string payload) => work.Protect(Required(payload));
    public string UnprotectWorkPayload(string ciphertext) => work.Unprotect(ciphertext);
    private static string Required(string value) => !string.IsNullOrWhiteSpace(value) ? value : throw new ArgumentException("A secret is required.");
}
