using MedicalDepot.Application.Sales;
using MedicalDepot.Domain.Inquiries;
using MedicalDepot.Domain.Sales;

namespace MedicalDepot.Application.Inquiries;

public record InquiryLineDto(Guid ProductId, string ProductName, int Quantity, bool IsPrescriptionOnly);

public record InquiryNoteDto(Guid Id, string Text, DateTimeOffset CreatedAt, string AuthorName)
{
    public static InquiryNoteDto From(InquiryNote n) => new(n.Id, n.Text, n.CreatedAt, n.AuthorName);
}

public record InquiryDto(
    Guid Id, string CustomerName, string Phone, string? Email, string? Message,
    InquiryStatus Status, DateTimeOffset CreatedAt, List<InquiryLineDto> Items, SaleDto? Sale,
    DateOnly? FollowUpOn, List<InquiryNoteDto> Notes)
{
    /// <param name="notes">The inquiry's notes (see <c>InquiryQueries.NotesFor</c>); listed newest first.</param>
    public static InquiryDto From(Inquiry i, IEnumerable<InquiryNote> notes) => new(
        i.Id, i.CustomerName, i.Phone, i.Email, i.Message, i.Status, i.CreatedAt,
        i.Items.Select(x => new InquiryLineDto(x.ProductId, x.ProductName, x.Quantity, x.IsPrescriptionOnly)).ToList(),
        i.Sales.FirstOrDefault(s => s.Status == SaleStatus.Completed) is { } sale ? SaleDto.From(sale, i.CustomerName) : null,
        i.FollowUpOn,
        notes.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Select(InquiryNoteDto.From).ToList());
}
