using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;

namespace PawCare.Extensions;

public static class SortLinkExt
{
    /// <summary>
    /// Renders an AJAX column-sort link. Reads current Sort/Dir from ViewData.
    /// </summary>
    public static IHtmlContent SortColumn(
        this IHtmlHelper html,
        string column,
        string label,
        string ajaxUpdate,
        object? filters = null)
    {
        var sort = html.ViewData["Sort"] as string;
        var dir = html.ViewData["Dir"] as string ?? "asc";
        var active = string.Equals(sort, column, StringComparison.OrdinalIgnoreCase);
        var arrow = active ? (dir == "asc" ? " ▲" : " ▼") : "";
        var nextDir = active && dir == "asc" ? "desc" : "asc";

        var routes = new RouteValueDictionary(filters);
        routes["sort"] = column;
        routes["dir"] = nextDir;

        var urlHelper = html.ViewContext.HttpContext.RequestServices
            .GetRequiredService<IUrlHelperFactory>()
            .GetUrlHelper(html.ViewContext);
        var href = urlHelper.Action("Index", routes) ?? "#";

        var a = new TagBuilder("a");
        a.AddCssClass("mg-sort");
        if (active) a.AddCssClass("active");
        a.MergeAttribute("href", href);
        a.MergeAttribute("data-ajax", "true");
        a.MergeAttribute("data-ajax-update", ajaxUpdate);
        a.MergeAttribute("data-ajax-loading", "#searchLoading");
        a.InnerHtml.Append(label + arrow);
        return a;
    }
}