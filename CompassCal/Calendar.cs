using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Json;

namespace CompassCal
{
    internal class Calendar : List<CalendarEvent>
    {
        public string Name { get; set; } = "CompassCal";
        public string ProdId { get; set; } = "-//CompassCal//Calendar Feed//EN";

        /// <summary>
        /// Dumps the calendar events to a JSON file.
        /// </summary>
        public void DumpToJson(string filePath)
        {
            var json = JsonSerializer.Serialize<List<CalendarEvent>>(this);
            File.WriteAllText(filePath, json);
        }

        /// <summary>
        /// Reads a calendar back from a JSON dump file.
        /// </summary>
        public static Calendar LoadFromJson(string filePath)
        {
            var json = File.ReadAllText(filePath);
            return JsonSerializer.Deserialize<Calendar>(json) ?? [];
        }

        public override string ToString()
        {
            var sb = new StringBuilder();

            sb.Append("BEGIN:VCALENDAR\r\n");
            sb.Append("VERSION:2.0\r\n");
            sb.Append("PRODID:").Append(ProdId).Append("\r\n");
            sb.Append("CALSCALE:GREGORIAN\r\n");
            sb.Append("METHOD:PUBLISH\r\n");
            sb.Append("X-WR-CALNAME:").Append(Name).Append("\r\n");

            foreach (CalendarEvent ev in this)
            {
                sb.Append(ev.ToString()).Append("\r\n");
            }

            sb.Append("END:VCALENDAR\r\n");

            return FoldLines(sb.ToString());
        }

        private static string FoldLines(string ics)
        {
            var result = new StringBuilder(ics.Length);
            var lines = ics.Split("\r\n");

            for (int i = 0; i < lines.Length; i++)
            {
                var line = lines[i];
                if (Encoding.UTF8.GetByteCount(line) <= 75)
                {
                    result.Append(line);
                }
                else
                {
                    int currentBytes = 0;
                    foreach (var rune in line.EnumerateRunes())
                    {
                        int runeBytes = rune.Utf8SequenceLength;
                        if (currentBytes + runeBytes > 75)
                        {
                            result.Append("\r\n ");
                            currentBytes = 1;
                        }
                        result.Append(rune);
                        currentBytes += runeBytes;
                    }
                }

                if (i < lines.Length - 1)
                {
                    result.Append("\r\n");
                }
            }

            return result.ToString();
        }
    }
}

