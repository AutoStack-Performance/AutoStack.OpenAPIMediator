using System.Security.Cryptography;
using System.Text;
using Mediator;
using Store.Commands;
using Store.Queries;
using Store.Results;
using Store.Models;

namespace Store.Application;

public sealed class Files(Orders orders) :
    ICommandHandler<ReadLabelCommand, string>,
    IQueryHandler<SelectRepresentationQuery, SelectRepresentationResult>,
    ICommandHandler<StoreAttachmentsCommand, string>,
    ICommandHandler<CheckFormatsCommand, Unit>,
    IQueryHandler<DownloadQuery, Stream>,
    ICommandHandler<HashFileCommand, string>
{
    public async ValueTask<string> Handle(ReadLabelCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return command.Input switch
        {
            ReadLabelApplicationJsonInput json => json.Body.Value,
            ReadLabelApplicationXWwwFormUrlencodedInput form => form.Body.Value,
            ReadLabelMultipartFormDataInput parts => parts.Body.Value,
            ReadLabelApplicationXmlInput xml => xml.Body.Value,
            ReadLabelTextPlainInput text => text.Body,
            ReadLabelApplicationOctetStreamInput binary => Convert.ToHexString(await SHA256.HashDataAsync(binary.Body, ct)),
            _ => throw new InvalidOperationException()
        };
    }

    public ValueTask<SelectRepresentationResult> Handle(SelectRepresentationQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult<SelectRepresentationResult>(query.Mode switch
        {
            0 => new SelectRepresentationOKTextPlain("text"),
            1 => new SelectRepresentationOKApplication("json"),
            2 => new SelectRepresentationOKAny(new MemoryStream([1, 2, 3])),
            3 => new SelectRepresentationNoContent(),
            _ => new SelectRepresentationStatus2XX(202, "queued", "next")
        });
    }

    public async ValueTask<string> Handle(StoreAttachmentsCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        var form = command.Input;
        await using var stream = form.Document.OpenReadStream();
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
        var images = string.Join(",", (form.Images ?? []).Select(image => $"{image.ContentType}:{image.Length}"));
        return $"{form.Fields.Title}|{form.Document.FileName}|{hash}|{images}";
    }

    public ValueTask<Unit> Handle(CheckFormatsCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(Unit.Value);
    }

    public ValueTask<Stream> Handle(DownloadQuery query, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult<Stream>(new MemoryStream(Encoding.UTF8.GetBytes(query.Id), writable: false));
    }

    public async ValueTask<string> Handle(HashFileCommand command, CancellationToken ct)
    {
        orders.Enter(ct);
        return Convert.ToHexString(await SHA256.HashDataAsync(command.Input, ct));
    }
}
