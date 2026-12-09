using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using PawCare.Services;
using Stripe;
using Stripe.Checkout;
using Microsoft.AspNetCore.Http.Headers;

namespace PawCare.Controllers;

public class StripeWebHookController(PaymentService payments, OrderService orders, IConfiguration config, ILogger<StripeWebHookController> logger) : Controller
{
    [AllowAnonymous, IgnoreAntiforgeryToken] //global antiforgerytoken filter would otherwise reject stripe
    [HttpPost("/stripe/webhook")]
    public async Task<IActionResult> Handle()
    {
        var json = await new StreamReader(Request.Body).ReadToEndAsync();

        Event ev;
        try
        {
            ev = EventUtility.ConstructEvent(json, Request.Headers["Stripe-Signature"],
                config["Stripe:WebhookSecret"], throwOnApiVersionMismatch: false);
        }
        catch (StripeException ex)
        {
            logger.LogWarning(ex, "Stripe webhook rejected: {Message}", ex.Message);
            return BadRequest();
        }

        if (ev.Type == "checkout.session.completed" && ev.Data.Object is Session s)
        {
            var isOrder = s.Metadata != null
                && s.Metadata.TryGetValue("kind", out var kind) && kind == "order";

            if (isOrder)
                await orders.MarkOrderPaidAsync(s.Id, s.PaymentIntentId);
            else
                await payments.MarkPaidAsync(s.Id, s.PaymentIntentId);
        }

        return Ok();
    }
}
