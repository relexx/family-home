using System.Security.Cryptography.X509Certificates;

namespace FamilyHome.Client.Sync;

/// <summary>Reads the device id from a device certificate: the family CA sets the <c>CN</c> to the device id.</summary>
public static class DeviceCertificate
{
    /// <summary>True when the certificate has its private key and its <c>CN</c> is a device id (GUID).</summary>
    public static bool TryGetDeviceId(X509Certificate2 certificate, out Guid deviceId)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        deviceId = Guid.Empty;
        return certificate.HasPrivateKey
            && Guid.TryParseExact(certificate.GetNameInfo(X509NameType.SimpleName, forIssuer: false), "D", out deviceId)
            && deviceId != Guid.Empty;
    }
}
