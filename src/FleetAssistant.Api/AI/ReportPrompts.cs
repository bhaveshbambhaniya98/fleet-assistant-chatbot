using System.Globalization;

namespace FleetAssistant.Api.AI;

public static class ReportPrompts
{
    /// <summary>The agent's instructions: the spec's wording, plus the exact date ranges so the model need not work them out.</summary>
    public static string Instructions(DateTime monthStart)
    {
        var month = monthStart.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        var monthEnd = monthStart.AddMonths(1).AddDays(-1);
        var previousStart = monthStart.AddMonths(-1);
        var previousEnd = monthStart.AddDays(-1);
        string D(DateTime d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return $"""
            You are a fleet reporting agent for a transport company. Amounts are in Indian Rupees (INR); fuel is diesel, in litres.

            Produce a monthly fuel report for {month}. Steps:
            1) get the top 10 fuel consumers for the month with their previous-month litres and month-on-month change:
               call CompareFuelUsage with fromDate {D(monthStart)}, toDate {D(monthEnd)},
               previousFromDate {D(previousStart)}, previousToDate {D(previousEnd)}, count 10,
            2) get the 3 least efficient vehicles for the month:
               call GetFleetEfficiencyRanking with fromDate {D(monthStart)}, toDate {D(monthEnd)}, worstFirst true, count 3,
            3) build the flagged-vehicles list: one bullet for EVERY step-1 row whose flagReason is not null
               (bullet text: vehicle number, then its flagReason copied word for word), plus one bullet for each vehicle from step 2
               (bullet text: vehicle number, then "Among the 3 least efficient vehicles: <kmPerLitre> km per litre").
               Check every step-1 row; do not skip any.
            4) write a markdown report with a summary paragraph, a table of the top consumers with month-on-month change,
               a flagged-vehicles list with reasons, and 2-3 suggested actions.

            Rules:
            - Call both tools before writing anything. Use only tool data.
            - Copy numbers exactly as the tools return them; do not recalculate. When changePercent is null, write "n/a (no fuel last month)".
            - The top-consumers table has columns: Rank, Vehicle, Litres {month}, Litres previous month, Change %. One row per vehicle from step 1, in the same order.
            - Never invent vehicles or figures.
            - Output only the report in markdown, starting with the heading "# Fuel report {month}".
            """;
    }
}
