namespace PawCare.Extensions;


// jQuery Unobtrusive
// data-ajax request, so the controller can answer with a partial view.
public static class HttpRequestExt
{
    public static bool IsAjax(this HttpRequest request)
        => request.Headers["X-Requested-With"] == "XMLHttpRequest";
}
