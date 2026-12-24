using System;
using System.Collections.Generic;
using System.ComponentModel;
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
        private ERest _type = ERest.Get;
        private EAuthorization _authorizationType = EAuthorization.Bearer;
        private string _token = string.Empty;
        private string _userName = string.Empty;
        private string _password = string.Empty;
        private string _body = string.Empty;
        private string _contentType = "application/json; charset=utf-8";
        private string _accept = "application/json";
        private int _timeout = 30000;

        /// <summary>
        /// Входы для параметров маршрута. Ключ — имя параметра без фигурных скобок.
        /// </summary>
        [Browsable(false)]
        public Dictionary<string, InputPort<string>> Params { get; init; } =
            new Dictionary<string, InputPort<string>>(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Постоянный вход общего назначения для связи графа.
        /// Его обработка в логике выполнения не связана с параметрами URL.
        /// </summary>
        [Browsable(false)]
        public InputPort<object?> Input { get; init; }

        [Browsable(false)]
        public OutputPort<HttpWebResponse> Response { get; init; }

        [Browsable(false)]
        public HttpWebResponse? Answer { get; private set; }

        [Browsable(false)]
        public override string NameType { get => "Rest"; }

        [Browsable(false)]
        public HttpStatusCode? StatusCode => Answer?.StatusCode;

        [Category("HTTP-запрос")]
        [DisplayName("URL")]
        [Description("Адрес запроса. Параметры вида {id} становятся портами, а имена query-параметров после ? — строками таблицы заголовков.")]
        public string Url
        {
            get => _url;
            set
            {
                string normalizedValue = value?.Trim() ?? string.Empty;
                if (_url == normalizedValue)
                {
                    return;
                }

                _url = normalizedValue;
                RebuildParams();
                SynchronizeHeadersFromUrl();
                OnPropertyChanged();
            }
        }

        [Category("HTTP-запрос")]
        [DisplayName("Метод HTTP")]
        [Description("Метод, используемый при выполнении REST-запроса.")]
        public ERest Type
        {
            get => _type;
            set => SetProperty(ref _type, value);
        }

        [Category("Авторизация")]
        [DisplayName("Способ авторизации")]
        [Description("Bearer использует токен, Basic — имя пользователя и пароль, «Нет» не добавляет заголовок Authorization.")]
        public EAuthorization AuthorizationType
        {
            get => _authorizationType;
            set => SetProperty(ref _authorizationType, value);
        }

        [Category("Авторизация")]
        [DisplayName("Токен")]
        [Description("Токен доступа для авторизации Bearer в заголовке Authorization.")]
        public string Token
        {
            get => _token;
            set => SetProperty(ref _token, value);
        }

        [Category("Авторизация")]
        [DisplayName("Имя пользователя")]
        [Description("Имя пользователя для Basic-авторизации.")]
        public string UserName
        {
            get => _userName;
            set => SetProperty(ref _userName, value);
        }

        [Category("Авторизация")]
        [DisplayName("Пароль")]
        [Description("Пароль для Basic-авторизации.")]
        public string Password
        {
            get => _password;
            set => SetProperty(ref _password, value);
        }

        [Category("HTTP-запрос")]
        [DisplayName("Cookies")]
        [Description("Cookies запроса. Заполните пустую строку таблицы — после сохранения появится новая.")]
        public Dictionary<string, string> Cookies { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        [Category("HTTP-запрос")]
        [DisplayName("Заголовки")]
        [Description("HTTP-заголовки. Ключи query-параметров URL подставляются автоматически и доступны только для заполнения значений.")]
        public Dictionary<string, string> Headers { get; } =
            new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        [Browsable(false)]
        public bool AreHeadersFromUrl { get; private set; }

        /// <summary>
        /// Тело запроса. Отправляется для POST, PUT и PATCH.
        /// </summary>
        [Category("Содержимое")]
        [DisplayName("Тело запроса")]
        [Description("Тело запроса для методов POST, PUT и PATCH.")]
        public string Body
        {
            get => _body;
            set => SetProperty(ref _body, value);
        }

        [Category("Содержимое")]
        [DisplayName("Content-Type")]
        [Description("MIME-тип тела запроса.")]
        public string ContentType
        {
            get => _contentType;
            set => SetProperty(ref _contentType, value);
        }

        [Category("HTTP-запрос")]
        [DisplayName("Accept")]
        [Description("Ожидаемый MIME-тип ответа сервера.")]
        public string Accept
        {
            get => _accept;
            set => SetProperty(ref _accept, value);
        }

        /// <summary>
        /// Таймаут в миллисекундах.
        /// </summary>
        [Category("HTTP-запрос")]
        [DisplayName("Таймаут, мс")]
        [Description("Время ожидания ответа сервера в миллисекундах.")]
        public int Timeout
        {
            get => _timeout;
            set => SetProperty(ref _timeout, value);
        }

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
            ApplyAuthorization(request);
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

        private void SynchronizeHeadersFromUrl()
        {
            string[] keys = ParseQueryKeys(_url);
            AreHeadersFromUrl = keys.Length > 0;
            Headers.Clear();

            foreach (string key in keys)
            {
                // Значения намеренно пустые: пользователь заполняет только их.
                Headers.Add(key, string.Empty);
            }

            OnPropertyChanged(nameof(AreHeadersFromUrl));
            OnPropertyChanged(nameof(Headers));
        }

        private static string[] ParseQueryKeys(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                return [];
            }

            try
            {
                string query;
                if (Uri.TryCreate(url, UriKind.Absolute, out Uri? absoluteUri))
                {
                    query = absoluteUri.Query;
                }
                else
                {
                    int queryStart = url.IndexOf('?');
                    query = queryStart >= 0 ? url[(queryStart + 1)..] : string.Empty;
                }

                int fragmentStart = query.IndexOf('#');
                if (fragmentStart >= 0)
                {
                    query = query[..fragmentStart];
                }

                query = query.TrimStart('?');
                if (query.Length == 0)
                {
                    return [];
                }

                var keys = new List<string>();
                foreach (string field in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
                {
                    string encodedKey = field.Split('=', 2)[0];
                    string key = Uri.UnescapeDataString(encodedKey.Replace("+", " ")).Trim();

                    if (key.Length > 0
                        && !keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                    {
                        keys.Add(key);
                    }
                }

                return keys.ToArray();
            }
            catch (UriFormatException)
            {
                return [];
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

        private void ApplyAuthorization(HttpWebRequest request)
        {
            string? authorization = AuthorizationType switch
            {
                EAuthorization.None => null,
                EAuthorization.Bearer when !string.IsNullOrWhiteSpace(Token) =>
                    $"Bearer {Token}",
                EAuthorization.Basic when !string.IsNullOrWhiteSpace(UserName)
                    || !string.IsNullOrEmpty(Password) =>
                    "Basic " + Convert.ToBase64String(
                        Encoding.UTF8.GetBytes($"{UserName}:{Password}")),
                _ => null
            };

            if (authorization is not null)
            {
                request.Headers[HttpRequestHeader.Authorization] = authorization;
            }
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
