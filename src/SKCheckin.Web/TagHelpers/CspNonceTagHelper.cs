using Microsoft.AspNetCore.Razor.TagHelpers;

namespace SKCheckin.Web.TagHelpers;

[HtmlTargetElement("script", Attributes = "csp-nonce")]
public class CspNonceTagHelper : TagHelper
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public CspNonceTagHelper(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        var nonce = _httpContextAccessor.HttpContext?.Items["CspNonce"]?.ToString();
        if (!string.IsNullOrEmpty(nonce))
        {
            output.Attributes.SetAttribute("nonce", nonce);
        }
        output.Attributes.RemoveAll("csp-nonce");
    }
}
