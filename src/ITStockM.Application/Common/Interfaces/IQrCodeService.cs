using ITStockM.Domain.Entities;

namespace ITStockM.Application.Common.Interfaces
{
    public interface IQrCodeService
    {
        byte[] GenerateQrCode(string content, int pixels = 300);
        string GenerateQrCodeBase64(string content, int pixels = 300);
        string GenerateMaterielQrCodeBase64(Materiel materiel, string baseUri, int pixels = 300);
    }
}
