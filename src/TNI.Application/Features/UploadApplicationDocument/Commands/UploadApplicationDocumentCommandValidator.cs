using FluentValidation;

using TNI.Domain.Enums;

namespace TNI.Application.Features.UploadApplicationDocument.Commands;

public sealed class UploadApplicationDocumentCommandValidator

    : AbstractValidator<UploadApplicationDocumentCommand>

{

    private const long MaxFileSizeBytes = 10 * 1024 * 1024;

    private static readonly string[] AllowedExtensions =

    [

        ".pdf",

        ".jpg",

        ".jpeg",

        ".png"

    ];

    private static readonly string[] AllowedContentTypes =

    [

        "application/pdf",

        "image/jpeg",

        "image/png"

    ];

    public UploadApplicationDocumentCommandValidator()

    {

        RuleFor(x => x.ApplicationId)

            .NotEmpty();

        RuleFor(x => x.DocumentType)

            .IsInEnum();

        RuleFor(x => x.OriginalFileName)

            .NotEmpty()

            .MaximumLength(255)

            .Must(HaveAllowedExtension)

            .WithMessage("Only PDF, JPG, JPEG and PNG files are allowed.");

        RuleFor(x => x.ContentType)

            .NotEmpty()

            .Must(x => AllowedContentTypes.Contains(

                x,

                StringComparer.OrdinalIgnoreCase))

            .WithMessage("Unsupported document content type.");

        RuleFor(x => x.FileSizeBytes)

            .GreaterThan(0)

            .LessThanOrEqualTo(MaxFileSizeBytes)

            .WithMessage("Maximum document size is 10 MB.");

        RuleFor(x => x.Content)

            .NotNull()

            .Must(x => x.CanRead)

            .WithMessage("A readable document stream is required.");

    }

    private static bool HaveAllowedExtension(string fileName)

    {

        var extension = Path.GetExtension(fileName);

        return AllowedExtensions.Contains(

            extension,

            StringComparer.OrdinalIgnoreCase);

    }

}
 