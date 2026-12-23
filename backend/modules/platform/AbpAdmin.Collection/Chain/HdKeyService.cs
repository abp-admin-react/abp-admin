using System;
using Nethereum.HdWallet;
using Volo.Abp.Security.Encryption;

namespace AbpAdmin.Collection.Chain;

public static class HdKeyService
{
    public const int GasAddressIndex = 1;

    public const int FirstUserAddressIndex = 2;

    public sealed class DecryptedMnemonic : IDisposable
    {
        internal string Words { get; private set; }

        public DecryptedMnemonic(string words)
        {
            Words = words;
        }

        public void Dispose()
        {
            Words = string.Empty;
        }
    }

    public static DecryptedMnemonic Unprotect(string cipher, string masterKey, IStringEncryptionService encryptor)
    {
        if (string.IsNullOrEmpty(cipher) || cipher.Length < 2)
        {
            throw new InvalidOperationException("Mnemonic cipher is missing or malformed.");
        }

        if (cipher[0] != '\u0001')
        {
            throw new InvalidOperationException($"Unknown mnemonic cipher version: 0x{(byte)cipher[0]:x2}.");
        }

        var words = encryptor.Decrypt(cipher[1..], masterKey);
        if (string.IsNullOrEmpty(words))
        {
            throw new InvalidOperationException("Mnemonic decryption produced no plaintext; master key mismatch?");
        }

        return new DecryptedMnemonic(words);
    }

    public static string Protect(string words, string masterKey, IStringEncryptionService encryptor)
    {
        return '\u0001' + encryptor.Encrypt(words, masterKey);
    }

    public static string? UnprotectPlain(string cipher, string masterKey, IStringEncryptionService encryptor)
    {
        if (string.IsNullOrEmpty(cipher) || cipher.Length < 2 || cipher[0] != '\u0001')
        {
            return null;
        }

        return encryptor.Decrypt(cipher[1..], masterKey);
    }

    public static string DeriveAddress(string words, int index)
    {
        return MakeWallet(words).GetAccount(index).Address;
    }

    public static string DerivePrivateKey(string words, int index)
    {
        return MakeWallet(words).GetAccount(index).PrivateKey;
    }

    internal static Wallet MakeWallet(string words)
    {
        return new Wallet(words, string.Empty, string.Empty, null);
    }

    public static string GenerateMnemonic()
    {
        var wallet = new Wallet(NBitcoin.Wordlist.English, NBitcoin.WordCount.TwentyFour,
            string.Empty, string.Empty, null);
        return string.Join(' ', wallet.Words);
    }
}
