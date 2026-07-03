using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using QRCoder;

namespace ITStockM.Infrastructure.Services
{
    public class QrCodeService : IQrCodeService
    {
        public byte[] GenerateQrCode(string content, int pixels = 300)
        {
            using var generator = new QRCodeGenerator();
            var qrData = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.Q);
            using var bitmap = new QRCode(qrData).GetGraphic(pixels);
            using var ms = new MemoryStream();
            bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
            return ms.ToArray();
        }

        public string GenerateQrCodeBase64(string content, int pixels = 300)
        {
            var bytes = GenerateQrCode(content, pixels);
            return Convert.ToBase64String(bytes);
        }

        public string GenerateMaterielQrCodeBase64(Materiel materiel, string baseUri, int pixels = 300)
        {
            var detailUrl = $"{baseUri.TrimEnd('/')}/materiel/qr/{materiel.Id}";
            return GenerateQrCodeBase64(detailUrl, pixels);
        }
    }
}
