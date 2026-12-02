using System.Diagnostics.CodeAnalysis;

using Backlog.Infrastructure.Web.SchemaOrg;
using Backlog.Modules.Capture.Ports;

namespace Backlog.Modules.Capture.Adapters.EventPages;

/// <summary>A schema.org date in Capture's words: the day, and the time and
/// offset only when the page gave them.</summary>
internal static class SchemaDates
{
    [return: NotNullIfNotNull(nameof(date))]
    public static CaptureEventDate? Captured(SchemaDate? date) =>
        date is null ? null : new CaptureEventDate(date.Date, date.Time, date.Offset);
}
