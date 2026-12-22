using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using VisualAPIOrchestrator.Classes.Intarface;
using VisualAPIOrchestrator.Enum;

namespace VisualAPIOrchestrator.Model
{
    public class NodeRest : Node
    {
        private static readonly Regex RouteParameterRegex = new Regex(
            @"\{(?<name>[^{}]+)\}",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);

        private string _url = string.Empty;

        /// <summary>
        /// Входы для параметров маршрута. Ключ — имя параметра без фигурных скобок.
        /// </summary>
        public Dictionary<string, InputPort<string>> Params { get; init; } =
            new Dictionary<string, InputPort<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Постоянный вход общего назначения для связи графа.
        /// Его обработка в логике выполнения не связана с параметрами URL.
        /// </summary>
        public InputPort<object?> Input { get; init; }

        public OutputPort<HttpWebResponse> Response { get; init; }

        public HttpWebResponse? Answer { get; private set; }
        public override string NameType { get => "Rest"; }

        public HttpStatusCode? StatusCode => Answer?.StatusCode;

        public string Url
        {
            get => _url;
            set
            {
                _url = value?.Trim() ?? string.Empty;
                RebuildParams();
            }
        }

        public ERest Type { get; set; } = ERest.Get;

        public string Token { get; set; } = string.Empty;

        public string TokenScheme { get; set; } = "Bearer";

        public Dictionary<string, string> Cookies { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public Dictionary<string, string> Headers { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Тело запроса. Отправляется для POST, PUT и PATCH.
        /// </summary>
        public string Body { get; set; } = string.Empty;

        public string ContentType { get; set; } = "application/json; charset=utf-8";

        public string Accept { get; set; } = "application/json";

        /// <summary>
        /// Таймаут в миллисекундах.
        /// </summary>
        public int Timeout { get; set; } = 30000;

        public NodeRest()
        {
            Name = "REST";
            Description = "HTTP REST request";
            Input = new InputPort<object?>("Input");
            Response = new OutputPort<HttpWebResponse>("Response");

            Inputs = Input;
            Outputs = Response;
        }

        protected override IEnumerable<IInputPort> EnumerateInputs()
        {
            foreach (IInputPort input in base.EnumerateInputs())
            {
                yield return input;
            }

            foreach (InputPort<string> param in Params.Values)
            {
                yield return param;
            }
        }

        public override void Run()
        {
            Answer = null;

            //Заполняем строку
            string requestUrl = BuildRequestUrl();
            var request = (HttpWebRequest)WebRequest.Create(requestUrl);

            request.Method = GetMethod();
            request.Timeout = Timeout;

            if (!string.IsNullOrWhiteSpace(Accept))
            {
                request.Accept = Accept;
            }

            bool hasBody = Type == ERest.Post || Type == ERest.Put || Type == ERest.Patch;
            byte[] body = Array.Empty<byte>();

            if (hasBody)
            {
                body = Encoding.UTF8.GetBytes(Body ?? string.Empty);
                request.ContentLength = body.Length;
                request.ContentType = ContentType;
            }

            ApplyHeaders(request);
            ApplyToken(request);
            ApplyCookies(request, requestUrl);

            if (body.Length > 0)
            {
                using (var stream = request.GetRequestStream())
                {
                    stream.Write(body, 0, body.Length);
                }
            }

            try
            {
                var response = (HttpWebResponse)request.GetResponse();
                Answer = response;
                Response.Value = response;
            }
            catch (WebException exception) when (exception.Response is HttpWebResponse response)
            {
                // HTTP-ошибки вроде 400/404/500 тоже содержат полезный ответ сервера.
                Answer = response;
                Response.Value = response;
            }
        }

        private void RebuildParams()
        {
            Params.Clear();

            string lastBlock = _url.Split('\\').Last();

            foreach (Match match in RouteParameterRegex.Matches(lastBlock))
            {
                string paramName = match.Groups["name"].Value.Trim();

                if (paramName.Length == 0 || Params.ContainsKey(paramName))
                {
                    continue;
                }

                var param = new InputPort<string>(paramName);
                Params.Add(paramName, param);
            }
        }

        private string BuildRequestUrl()
        {
            if (string.IsNullOrWhiteSpace(Url))
            {
                throw new InvalidOperationException("Не задан URL REST-запроса.");
            }

            string result = Url;

            foreach (var param in Params)
            {
                List<string> values = param.Value.Values.ToList();

                if (values.Count != 1)
                {
                    throw new InvalidOperationException(
                        $"Параметр '{param.Key}' должен иметь ровно одно подключение. " +
                        $"Текущее количество: {values.Count}.");
                }

                string value = values[0] ??
                    throw new InvalidOperationException($"Параметр '{param.Key}' содержит null.");

                string encodedValue = Uri.EscapeDataString(value);
                string pattern = @"\{\s*" + Regex.Escape(param.Key) + @"\s*\}";

                result = Regex.Replace(
                    result,
                    pattern,
                    _ => encodedValue,
                    RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            }

            return result;
        }

        private string GetMethod()
        {
            return Type switch
            {
                ERest.Post => "POST",
                ERest.Get => "GET",
                ERest.Patch => "PATCH",
                ERest.Put => "PUT",
                ERest.Delete => "DELETE",
                _ => throw new ArgumentOutOfRangeException(nameof(Type), Type, "Неизвестный HTTP-метод.")
            };
        }

        private void ApplyHeaders(HttpWebRequest request)
        {
            foreach (KeyValuePair<string, string> header in Headers)
            {
                switch (header.Key.ToLowerInvariant())
                {
                    case "accept":
                        request.Accept = header.Value;
                        break;
                    case "content-type":
                        request.ContentType = header.Value;
                        break;
                    case "user-agent":
                        request.UserAgent = header.Value;
                        break;
                    default:
                        request.Headers[header.Key] = header.Value;
                        break;
                }
            }
        }

        private void ApplyToken(HttpWebRequest request)
        {
            if (string.IsNullOrWhiteSpace(Token))
            {
                return;
            }

            request.Headers[HttpRequestHeader.Authorization] =
                string.IsNullOrWhiteSpace(TokenScheme)
                    ? Token
                    : $"{TokenScheme} {Token}";
        }

        private void ApplyCookies(HttpWebRequest request, string requestUrl)
        {
            if (Cookies.Count == 0)
            {
                return;
            }

            var uri = new Uri(requestUrl);
            request.CookieContainer = new CookieContainer();

            foreach (KeyValuePair<string, string> cookie in Cookies)
            {
                request.CookieContainer.Add(uri, new Cookie(cookie.Key, cookie.Value));
            }
        }
    }
}
