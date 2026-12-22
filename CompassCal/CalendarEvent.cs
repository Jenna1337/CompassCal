using System;
using System.Globalization;
using System.Text;

namespace CompassCal
{
    /*
    eventprop  = *(
        ;
        ; The following are REQUIRED,
        ; but MUST NOT occur more than once.
        ;
        dtstamp / uid /
        ;
        ; The following is REQUIRED if the component
        ; appears in an iCalendar object that doesn't
        ; specify the "METHOD" property; otherwise, it
        ; is OPTIONAL; in any case, it MUST NOT occur
        ; more than once.
        ;
        dtstart /
        ;
        ; The following are OPTIONAL,
        ; but MUST NOT occur more than once.
        ;
        class / created / description / geo /
        last-mod / location / organizer / priority /
        seq / status / summary / transp /
        url / recurid /
        ;
        ; The following is OPTIONAL,
        ; but SHOULD NOT occur more than once.
        ;
        rrule /
        ;
        ; Either 'dtend' or 'duration' MAY appear in
        ; a 'eventprop', but 'dtend' and 'duration'
        ; MUST NOT occur in the same 'eventprop'.
        ;
        dtend / duration /
        ;
        ; The following are OPTIONAL,
        ; and MAY occur more than once.
        ;
        attach / attendee / categories / comment /
        contact / exdate / rstatus / related /
        resources / rdate / x-prop / iana-prop
        ;
    )
    */
    //Note : Dates are formatted in  format
    /// <summary>
    /// Represents an iCalendar VEVENT component.
    /// </summary>
    /// <param name="DtStamp">UTC timestamp of when the object was created/serialized.</param>
    /// <param name="Uid">Globally unique identifier for the event.</param>
    /// <param name="DtStart">When the event actually starts.</param>
    /// <param name="DtEnd">When the event ends.</param>
    /// <param name="Sequence">The revision sequence number of the event within a sequence of revisions.</param>
    /// <param name="Summary">The text that appears as the event title.</param>
    /// <param name="Description">A more complete description of the event than that provided by the "SUMMARY" property.</param>
    /// <param name="Location">The location of the event.</param>
    public readonly record struct CalendarEvent
    (
        DateTime DtStamp,
        string Uid,
        DateTime DtStart,
        DateTime DtEnd,
        int Sequence,
        string Summary,
        string Description,
        string Location
    )
    {
        /// <inheritdoc cref="CalendarEvent" path="/summary" />
        /// <param name="DtStamp"><inheritdoc cref="DtStamp" path="/summary"/></param>
        /// <param name="Uid"><inheritdoc cref="Uid" path="/summary"/></param>
        /// <param name="Date">The local date when the event takes place.</param>
        /// <param name="StartTime">The local time when the event starts.</param>
        /// <param name="EndTime">The local time when the event ends.</param>
        /// <param name="Sequence"><inheritdoc cref="Sequence" path="/summary"/></param>
        /// <param name="Summary"><inheritdoc cref="Summary" path="/summary"/></param>
        /// <param name="Description"><inheritdoc cref="Description" path="/summary"/></param>
        /// <param name="Location"><inheritdoc cref="Location" path="/summary"/></param>
        public CalendarEvent(
            DateTime DtStamp,
            string Uid,
            DateOnly Date,
            TimeOnly StartTime,
            TimeOnly EndTime,
            int Sequence,
            string Summary,
            string Description,
            string Location
        ) : this(
                DtStamp,
                Uid,
                Date.ToDateTime(StartTime, DateTimeKind.Local),
                Date.ToDateTime(EndTime, DateTimeKind.Local),
                Sequence,
                Summary,
                Description,
                Location)
        {
        }

        public override string ToString()
        {
            var sb = new StringBuilder();

            sb.Append("BEGIN:VEVENT\r\n");
            sb.Append("UID:").Append(Uid).Append("\r\n");
            sb.Append("DTSTAMP:").Append(FormatUtc(DtStamp)).Append("\r\n");
            sb.Append("DTSTART:").Append(FormatUtc(DtStart)).Append("\r\n");
            sb.Append("DTEND:").Append(FormatUtc(DtEnd)).Append("\r\n");
            sb.Append("SEQUENCE:").Append(Sequence).Append("\r\n");
            sb.Append("SUMMARY:").Append(EscapeText(Summary)).Append("\r\n");
            sb.Append("DESCRIPTION:").Append(EscapeText(Description)).Append("\r\n");

            if (!string.IsNullOrWhiteSpace(Location))
            {
                sb.Append("LOCATION:").Append(EscapeText(Location)).Append("\r\n");
            }

            sb.Append("END:VEVENT");

            return sb.ToString();
        }

        private const string UtcFormat = "yyyyMMdd'T'HHmmss'Z'";
        private static string FormatUtc(DateTime dt)
        {
            return dt.ToUniversalTime().ToString(UtcFormat, CultureInfo.InvariantCulture);
        }
        private static string EscapeText(string? value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;

            return value
                .Replace("\\", "\\\\")
                .Replace(";", "\\;")
                .Replace(",", "\\,")
                .Replace("\r\n", "\\n")
                .Replace("\n", "\\n");
        }
    }
}
