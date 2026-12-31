namespace Memorial.Api.Shared.Cryptography;

public interface IKekProvider
{
    string KeyId { get; }
    byte[] WrapDek(byte[] dek);
    byte[] UnwrapDek(byte[] wrappedDek);
}
