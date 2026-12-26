namespace FamilyHome.Shared.Model;

/// <summary>An event. Only <see cref="Security.PermissionRules"/> uses it so far; the calendar feature adds storage and
/// sync (docs/BACKLOG.md, "Calendar").</summary>
public class CalendarEvent : EntityBase
{
    public Guid CalendarId { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Location { get; set; }

    /// <summary>Local wall-clock time in <see cref="TimeZoneId"/>; for all-day events only the date counts.</summary>
    public DateTime StartLocal { get; set; }
    public DateTime EndLocal { get; set; }
    public string TimeZoneId { get; set; } = "Europe/Berlin";
    public bool IsAllDay { get; set; }

    /// <summary>Denormalized for range queries; for a series the start of the first occurrence.</summary>
    public DateTimeOffset StartUtc { get; set; }
    public DateTimeOffset EndUtc { get; set; }

    /// <summary>RFC 5545 RRULE without the "RRULE:" prefix, e.g. "FREQ=WEEKLY;BYDAY=TU".</summary>
    public string? RRule { get; set; }
    public List<DateTime> ExDates { get; set; } = [];

    public Guid? CategoryId { get; set; }
    public bool IsPrivate { get; set; }
    public Guid? DropOffPersonId { get; set; }
    public Guid? PickUpPersonId { get; set; }

    public string? ExternalUid { get; set; }
    public string? ExternalEtag { get; set; }
}
