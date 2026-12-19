using FourFiftyMl.Models;
using Microsoft.AspNetCore.Html;

namespace FourFiftyMl.Services;

public static class Ui
{
    public static IHtmlContent UrgencyPill(Urgency u) => u switch
    {
        Urgency.Critical => new HtmlString($"<span class=\"pill p-critical\">{I18n.Tr("Critical")}</span>"),
        Urgency.Urgent => new HtmlString($"<span class=\"pill p-urgent\">{I18n.Tr("Urgent")}</span>"),
        _ => new HtmlString($"<span class=\"pill p-planned\">{I18n.Tr("Planned")}</span>")
    };

    public static IHtmlContent StatusPill(RequestStatus s) => s switch
    {
        RequestStatus.Open => new HtmlString($"<span class=\"pill p-warn\">{I18n.Tr("Open")}</span>"),
        RequestStatus.Fulfilled => new HtmlString($"<span class=\"pill p-ok\">{I18n.Tr("Fulfilled")}</span>"),
        RequestStatus.Cancelled => new HtmlString($"<span class=\"pill p-mute\">{I18n.Tr("Cancelled")}</span>"),
        _ => new HtmlString($"<span class=\"pill p-mute\">{I18n.Tr("Expired")}</span>")
    };

    public static IHtmlContent ResponsePill(AlertResponse r, RequestStatus status) => r switch
    {
        AlertResponse.Accepted => new HtmlString($"<span class=\"pill p-ok\">{I18n.Tr("Accepted")}</span>"),
        AlertResponse.Donated => new HtmlString($"<span class=\"pill p-ok\">{I18n.Tr("Donated")}</span>"),
        AlertResponse.Declined => new HtmlString($"<span class=\"pill p-mute\">{I18n.Tr("Declined")}</span>"),
        _ when status == RequestStatus.Open => new HtmlString($"<span class=\"pill p-warn\">{I18n.Tr("Awaiting reply")}</span>"),
        _ => new HtmlString($"<span class=\"pill p-mute\">{I18n.Tr("No reply")}</span>")
    };

    public static IHtmlContent EligPill(Eligibility e) => e.IsEligible
        ? new HtmlString($"<span class=\"pill p-ok\">{I18n.Tr("Eligible")}</span>")
        : new HtmlString($"<span class=\"pill p-warn\">{System.Net.WebUtility.HtmlEncode(e.Reasons.First())}</span>");

    public static IHtmlContent Bags(int units, int filled)
    {
        var sb = new System.Text.StringBuilder("<span class=\"bags\" aria-hidden=\"true\">");
        for (var i = 0; i < units; i++) sb.Append(i < filled ? "<i class=\"on\"></i>" : "<i></i>");
        return new HtmlString(sb.Append("</span>").ToString());
    }

    public static string KindClass(string kind) => kind switch
    {
        "request" => "bg-danger",
        "ok" => "bg-success",
        "warn" => "bg-warning",
        _ => "bg-secondary"
    };
}