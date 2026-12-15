using Mediator;
using Store.Catalog.Queries;

namespace Store.Application;

public sealed class WireHandler(Orders orders) :
    IQueryHandler<ReadMatrixpathCompactStringQuery, string>,
    IQueryHandler<ReadMatrixpathCompactArrayQuery, string>,
    IQueryHandler<ReadMatrixpathCompactObjectQuery, string>,
    IQueryHandler<ReadMatrixpathExplodedStringQuery, string>,
    IQueryHandler<ReadMatrixpathExplodedArrayQuery, string>,
    IQueryHandler<ReadMatrixpathExplodedObjectQuery, string>,
    IQueryHandler<ReadLabelpathCompactStringQuery, string>,
    IQueryHandler<ReadLabelpathCompactArrayQuery, string>,
    IQueryHandler<ReadLabelpathCompactObjectQuery, string>,
    IQueryHandler<ReadLabelpathExplodedStringQuery, string>,
    IQueryHandler<ReadLabelpathExplodedArrayQuery, string>,
    IQueryHandler<ReadLabelpathExplodedObjectQuery, string>,
    IQueryHandler<ReadSimpleheaderCompactStringQuery, string>,
    IQueryHandler<ReadSimpleheaderCompactArrayQuery, string>,
    IQueryHandler<ReadSimpleheaderCompactObjectQuery, string>,
    IQueryHandler<ReadSimpleheaderExplodedStringQuery, string>,
    IQueryHandler<ReadSimpleheaderExplodedArrayQuery, string>,
    IQueryHandler<ReadSimpleheaderExplodedObjectQuery, string>,
    IQueryHandler<ReadSimplepathCompactStringQuery, string>,
    IQueryHandler<ReadSimplepathCompactArrayQuery, string>,
    IQueryHandler<ReadSimplepathCompactObjectQuery, string>,
    IQueryHandler<ReadSimplepathExplodedStringQuery, string>,
    IQueryHandler<ReadSimplepathExplodedArrayQuery, string>,
    IQueryHandler<ReadSimplepathExplodedObjectQuery, string>,
    IQueryHandler<ReadFormqueryCompactStringQuery, string>,
    IQueryHandler<ReadFormqueryCompactArrayQuery, string>,
    IQueryHandler<ReadFormqueryCompactObjectQuery, string>,
    IQueryHandler<ReadFormqueryExplodedStringQuery, string>,
    IQueryHandler<ReadFormqueryExplodedArrayQuery, string>,
    IQueryHandler<ReadFormqueryExplodedObjectQuery, string>,
    IQueryHandler<ReadSpaceDelimitedqueryCompactArrayQuery, string>,
    IQueryHandler<ReadSpaceDelimitedqueryCompactObjectQuery, string>,
    IQueryHandler<ReadPipeDelimitedqueryCompactArrayQuery, string>,
    IQueryHandler<ReadPipeDelimitedqueryCompactObjectQuery, string>,
    IQueryHandler<SearchNestedQuery, string>,
    IQueryHandler<ReadDeepObjectqueryExplodedObjectQuery, string>
{
    private ValueTask<string> Echo(string? text, CancellationToken ct)
    {
        orders.Enter(ct);
        return ValueTask.FromResult(text ?? "missing");
    }

    public ValueTask<string> Handle(ReadMatrixpathCompactStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadMatrixpathCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadMatrixpathCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadMatrixpathExplodedStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadMatrixpathExplodedArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadMatrixpathExplodedObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadLabelpathCompactStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadLabelpathCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadLabelpathCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadLabelpathExplodedStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadLabelpathExplodedArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadLabelpathExplodedObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadSimpleheaderCompactStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadSimpleheaderCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadSimpleheaderCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadSimpleheaderExplodedStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadSimpleheaderExplodedArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadSimpleheaderExplodedObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadSimplepathCompactStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadSimplepathCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadSimplepathCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadSimplepathExplodedStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadSimplepathExplodedArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadSimplepathExplodedObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadFormqueryCompactStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadFormqueryCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadFormqueryCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadFormqueryExplodedStringQuery q, CancellationToken ct) =>
        Echo(q.Item, ct);
    public ValueTask<string> Handle(ReadFormqueryExplodedArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadFormqueryExplodedObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadSpaceDelimitedqueryCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadSpaceDelimitedqueryCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(ReadPipeDelimitedqueryCompactArrayQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : string.Join("|", q.Item), ct);
    public ValueTask<string> Handle(ReadPipeDelimitedqueryCompactObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
    public ValueTask<string> Handle(SearchNestedQuery q, CancellationToken ct) =>
        Echo(string.Join("|", q.Filter.Items.Select(item => $"{item.Sku}:{string.Join(",", item.Limits.Counts)}")), ct);
    public ValueTask<string> Handle(ReadDeepObjectqueryExplodedObjectQuery q, CancellationToken ct) =>
        Echo(q.Item == null ? null : $"{q.Item.X}|{q.Item.Y}", ct);
}
