using Gamma.Erp.Models.Payments;
using Microsoft.EntityFrameworkCore;
using MigraDoc.DocumentObjectModel;
using QRCoder;
using static Gamma.Erp.Services.Printing.PdfLayout;

namespace Gamma.Erp.Services.Printing;

/// <summary>
/// The fiscal block under a printed bill (Fiskalizimi): the codes the tax authority gave (FIC/NIVF, IIC/NSLF, the fiscal number, the EIC of an
/// e-invoice) and the QR code of its verification link. A bill sent but not confirmed prints "Not fiscalised"; a document never sent prints nothing.
/// </summary>
public sealed partial class PrintService
{
    private static readonly string[] Reported = ["Invoice", "Cancellation", "Correction"];

    private async Task FiscalBlockAsync(Section section, Guid documentId, string language, CancellationToken ct)
    {
        var receipts = await db.Set<FiscalReceipt>().AsNoTracking()
            .Where(r => r.DocumentId == documentId && Reported.Contains(r.Operation))
            .OrderByDescending(r => r.ConfirmedOn).ThenByDescending(r => r.DeclaredOn)
            .ToListAsync(ct).ConfigureAwait(false);
        if (receipts.Count == 0)
        {
            return;
        }

        var block = section.AddParagraph();
        block.Format.SpaceBefore = Unit.FromPoint(12);
        if (receipts.FirstOrDefault(r => r.AuthorityCode is { Length: > 0 }) is not { } fiscal)
        {
            block.AddFormattedText(Word(language, "notFiscalised"), TextFormat.Bold);
            return;
        }

        if (fiscal.QrText is { Length: > 0 } link)
        {
            using var generator = new QRCodeGenerator();
            using var data = generator.CreateQrCode(link, QRCodeGenerator.ECCLevel.M, forceUtf8: true);
            // With its colours named: the PDF library does not read the black-and-white kind of PNG.
            var png = new PngByteQRCode(data).GetGraphic(8, [0, 0, 0], [255, 255, 255]);
            var image = block.AddImage("base64:" + Convert.ToBase64String(png));
            image.Width = Unit.FromCentimeter(3);
            image.LockAspectRatio = true;
        }

        foreach (var (key, value) in new[] { ("fiscalNumber", fiscal.InvoiceNumber), ("fiscalCode", fiscal.AuthorityCode), ("issuerCode", fiscal.Hash), ("eic", fiscal.Eic) })
        {
            if (value is { Length: > 0 })
            {
                var line = section.AddParagraph($"{Word(language, key)}: {value}");
                line.Format.Font.Size = 8;
            }
        }
    }
}
