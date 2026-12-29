using Abp.Configuration.Startup;
using Abp.Dependency;
using System;
using System.Security.Cryptography;
using System.Text;

namespace Nabda.Files;

/// <summary>
/// Closes private files on the disk and in its backups. The key comes from the passphrase of the server, so without that
/// the files are lost, as the secret settings in the database are.
/// </summary>
public class FileCipher : ITransientDependency
{
    /// <summary>At the start of a closed file. No accepted type of file starts like this.</summary>
    private static readonly byte[] Mark = "NBDENC1\0"u8.ToArray();

    private const int NonceLength = 12;
    private const int TagLength = 16;
    private const int HeaderLength = 8 + NonceLength + TagLength; // 8 for the mark

    private readonly IAbpStartupConfiguration _configuration;

    public FileCipher(IAbpStartupConfiguration configuration)
    {
        _configuration = configuration;
    }

    /// <param name="path">Where it is kept. It opens nowhere else, so files cannot be exchanged on the disk.</param>
    public byte[] Close(string path, byte[] content)
    {
        var file = new byte[HeaderLength + content.Length];
        Mark.CopyTo(file, 0);
        var nonce = file.AsSpan(Mark.Length, NonceLength);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(GetKey(), TagLength);
        cipher.Encrypt(
            nonce, content, file.AsSpan(HeaderLength), file.AsSpan(Mark.Length + NonceLength, TagLength),
            Encoding.UTF8.GetBytes(path));

        return file;
    }

    /// <summary>A file from before files were closed comes back as it is.</summary>
    /// <exception cref="CryptographicException">It was changed on the disk, or the passphrase is another one.</exception>
    public byte[] Open(string path, byte[] file)
    {
        if (!file.AsSpan().StartsWith(Mark))
        {
            return file;
        }

        if (file.Length < HeaderLength)
        {
            throw new CryptographicException("The file is not complete.");
        }

        var content = new byte[file.Length - HeaderLength];
        using var cipher = new AesGcm(GetKey(), TagLength);
        cipher.Decrypt(
            file.AsSpan(Mark.Length, NonceLength), file.AsSpan(HeaderLength),
            file.AsSpan(Mark.Length + NonceLength, TagLength), content, Encoding.UTF8.GetBytes(path));

        return content;
    }

    private byte[] GetKey()
    {
        return HKDF.DeriveKey(
            HashAlgorithmName.SHA256,
            Encoding.UTF8.GetBytes(_configuration.Settings.SettingEncryptionConfiguration.DefaultPassPhrase),
            32,
            info: Encoding.UTF8.GetBytes("Nabda.Files"));
    }
}
