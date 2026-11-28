#if !NETFRAMEWORK

using System.Net;
using System.Text.Encodings.Web;

namespace HtmlToPdf
{
	/// <summary>
	/// Sostituto di System.Web.HttpUtility per .NET moderno.
	/// </summary>
	internal static class EncodingHelper
	{
		public static string HtmlAttributeEncode(string Value)
		{
			if(string.IsNullOrEmpty(Value))
			{
				return(Value);
			}

			return(WebUtility.HtmlEncode(Value));
		}

		public static string JavaScriptStringEncode(string Value)
		{
			if(Value == null)
			{
				return("");
			}

			return(JavaScriptEncoder.Default.Encode(Value));
		}
	}
}

#endif
