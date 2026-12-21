using System.IO;
using System.Threading;
using System.Threading.Tasks;

namespace TNI.Application.Abstractions.Documents;
public interface IDocumentContentValidator
{
   Task ValidateAsync(
       Stream content,
       string originalFileName,
       string contentType,
       long fileSizeBytes,
       CancellationToken cancellationToken = default);
}