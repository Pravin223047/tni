using Microsoft.AspNetCore.Http;
using TNI.Domain.Enums;

namespace TNI.API.Models.Applications;

public class UploadApplicationDocumentRequest
{
    public TniDocumentType DocumentType { get; set; }
    public IFormFile? File { get; set; }

    public bool ConfirmReplacement { get; set; } = false;
}