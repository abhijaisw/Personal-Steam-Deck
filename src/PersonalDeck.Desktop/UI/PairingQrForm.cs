using System.Runtime.Versioning;
using System.Text.Json;
using PersonalDeck.Contracts.Pairing;
using PersonalDeck.Contracts.Serialization;
using QRCoder;

namespace PersonalDeck.Desktop.UI;

[SupportedOSPlatform("windows")]
public sealed class PairingQrForm : Form
{
    public PairingQrForm(PairingQrPayload payload)
    {
        Text = $"Pair Device — {payload.HostName}";
        Size = new Size(380, 470);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;

        var json = JsonSerializer.Serialize(payload, ContractsJsonContext.Default.PairingQrPayload);
        using var qrGen = new QRCodeGenerator();
        using var qrData = qrGen.CreateQrCode(json, QRCodeGenerator.ECCLevel.M);
        var pngQr = new PngByteQRCode(qrData);
        var pngBytes = pngQr.GetGraphic(8);

        var ms = new MemoryStream(pngBytes);
        var image = Image.FromStream(ms);

        var pictureBox = new PictureBox
        {
            Image = image,
            SizeMode = PictureBoxSizeMode.Zoom,
            Dock = DockStyle.Top,
            Height = 310,
            Padding = new Padding(12)
        };

        var infoLabel = new Label
        {
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Segoe UI", 10f, FontStyle.Regular),
            Text = $"Host: {payload.HostName}\nSAS Code: {payload.SasCode}\nCert: {payload.CertFingerprintSha256[..16]}...\nExpires in 120 seconds"
        };

        Controls.Add(infoLabel);
        Controls.Add(pictureBox);

        FormClosed += (_, _) =>
        {
            pictureBox.Image = null;
            image.Dispose();
            ms.Dispose();
        };
    }
}
