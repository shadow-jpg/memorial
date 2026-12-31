namespace Memorial.Api.Shared.Cryptography;

public interface IFieldEncryptionService
{
    string Encrypt(string plaintext, string contextAad);
    string Decrypt(string protectedValue, string contextAad);
}
