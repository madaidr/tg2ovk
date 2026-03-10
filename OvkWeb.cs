using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using HtmlAgilityPack;
using System.Text.Json;
using System.Reflection.Metadata;
using static System.Net.Mime.MediaTypeNames;

namespace tg2ovk
{
    internal class OvkWeb
    {
        private readonly HttpClient _httpClient;
        private CookieContainer cookieContainer;
        private HttpClientHandler handler;
        private string url = "https://ovk.to/";
        private string cookieFile = "cookies.json";

        public int groupId { get; set; } = 55555;
        public string Login { get; set; } = "LoginOVK";
        public string Password { get; set; } = "PassOVK";
        public OvkWeb()
        {
            cookieContainer = new CookieContainer();
            handler = new HttpClientHandler
            {
                CookieContainer = cookieContainer,
                UseCookies = true
            };
            _httpClient = new HttpClient(handler);
            _httpClient.DefaultRequestHeaders.Add("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/138.0.0.0 Safari/537.36");
            LoadCookies();
        }
        private void LoadCookies()
        {
            if (File.Exists(cookieFile))
            {
                try
                {
                    var json = File.ReadAllText(cookieFile);
                    var cookies = JsonSerializer.Deserialize<Cookie[]>(json);
                    if (cookies != null)
                    {
                        foreach (var cookie in cookies)
                        {
                            // Проверяем срок жизни куки
                            if (!cookie.Expired && (cookie.Expires == DateTime.MinValue || cookie.Expires > DateTime.Now))
                            {
                                cookieContainer.Add(new Uri(url), cookie);
                            }
                        }
                    }
                }
                catch
                {
                    // Ошибка чтения json, игнорируем
                }
            }
        }
        private void SaveCookies()
        {
            var cookies = cookieContainer.GetCookies(new Uri(url));
            var cookieArray = new Cookie[cookies.Count];
            cookies.CopyTo(cookieArray, 0);
            var json = JsonSerializer.Serialize(cookieArray);
            File.WriteAllText(cookieFile, json);
        }
        public async Task<string> GetHash()
            {
                var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, $"{url}");
                var response = await _httpClient.SendAsync(httpRequestMessage);
                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    File.WriteAllText("web.html", responseContent);
                    var doc = new HtmlDocument();
                    doc.LoadHtml(responseContent);
                    var inputNode = doc.DocumentNode.SelectSingleNode("//input[@name='hash']");

                    // Получаем значение атрибута value
                    if (inputNode != null)
                    {
                        string value = inputNode.GetAttributeValue("value", "");
                    /*var cookie = new Cookie("cookiesAgreed", "true")
                    {
                        Expires = DateTime.UtcNow.AddMilliseconds(40000000000),
                        Path = "/",
                        // Можно явно указать домен, если необходимо:
                        Domain = "ovk.to",
                        HttpOnly = false,
                        Secure = false,
                    };

                    cookieContainer.Add(new Uri("https://ovk.to"), cookie);*/
                    return value;
                    }
                    return null;
                }
                else
                {
                    Console.WriteLine("Ошибка");
                    return null;
                    // обработка ошибок
                }


            }
       public async Task LoginForm()
            {
            // Проверяем, есть ли действующие куки
            var cookies = cookieContainer.GetCookies(new Uri(url));
            bool hasValidCookie = cookies.Count > 0;

            if (hasValidCookie)
            {
                Console.WriteLine("Куки найдены, логин не требуется.");
                return; // Можно сразу работать с сайтом
            }
            string hash = await GetHash();
            Console.WriteLine(hash);
            var content = new FormUrlEncodedContent(new[]
               {
                    new KeyValuePair<string, string>("login", Login),
                    new KeyValuePair<string, string>("password", Password),
                    new KeyValuePair<string, string>("hash", hash)
                });
                var httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, $"{url}login")
                {
                    Content = content
                };
            httpRequestMessage.Headers.Add("authority", "ovk.to");
            httpRequestMessage.Headers.Add("method", "POST");
            httpRequestMessage.Headers.Add("path", "/login");
            httpRequestMessage.Headers.Add("scheme", "https");
            httpRequestMessage.Headers.Add("dnt", "1");
            httpRequestMessage.Headers.Add("origin", "https://ovk.to");
            httpRequestMessage.Headers.Add("priority", "u=0, i");
            httpRequestMessage.Headers.Add("referer", "https://ovk.to/");
            //httpRequestMessage.Headers.Add("accept", "text/html,application/xhtml+xml,application/xml;q=0.9,image/avif,image/webp,image/apng,*/*;q=0.8,application/signed-exchange;v=b3;q=0.7");
                var response = await _httpClient.SendAsync(httpRequestMessage);
            int code = (int)response.StatusCode;

            Console.WriteLine(code);
            if (response.IsSuccessStatusCode)
                {
                   
                    // Успешный вход, сохраняем содержимое страницы
                    var responseContent = await response.Content.ReadAsStringAsync();
                    File.WriteAllText("web1.html", responseContent);

                    // Получение Referer из исходного запроса, если он есть
                    var referer = response.RequestMessage.Headers.Referrer?.ToString();

                    // Или, если нужен заголовок из ответа (обычно его нет)
                    //var referer = response.Headers.Contains("Referer") ? response.Headers.GetValues("Referer").FirstOrDefault() : null;

                    // Обработка referer при необходимости
                    Console.WriteLine($"Referer: {referer}");
                    SaveCookies();
                }
                else
                {
                    Console.WriteLine("Ошибка");
                    // Обработка ошибок
                }

            }

        public async Task<string> GetHashPost(string html)
        {
            // Загружаем HTML
            HtmlDocument doc = new HtmlDocument();
            doc.LoadHtml(html);

            // Находим элемент с классом "post-buttons"
            var postButtonsNode = doc.DocumentNode.SelectSingleNode("//div[contains(@class, 'post-buttons')]");

            if (postButtonsNode != null)
            {
                // Находим input с name="hash" внутри этого блока
                var hashInputNode = postButtonsNode.SelectSingleNode(".//input[@name='hash']");

                if (hashInputNode != null)
                {
                    // Получаем значение атрибута value
                    string hashValue = hashInputNode.GetAttributeValue("value", "");
                    Console.WriteLine(hashValue);
                    return hashValue   ;
                }
            }
            return null;
        }
        public async Task<string> GetHashPostUpload(string html)
        {
            // Загружаем HTML
            HtmlDocument doc = new HtmlDocument();
            doc.LoadHtml(html);

            // Находим элемент с id="profile_links"
            var profileLinksNode = doc.DocumentNode.SelectSingleNode("//div[@id='profile_links']");

            if (profileLinksNode != null)
            {
                // Находим input с name="hash" внутри этого блока
                var hashInputNode = profileLinksNode.SelectSingleNode(".//input[@name='hash']");

                if (hashInputNode != null)
                {
                    // Получаем значение атрибута value
                    string hashValue = hashInputNode.GetAttributeValue("value", "");
                    Console.WriteLine(hashValue);
                    return hashValue;
                }
            }
            return null;
        }

        public async Task<string> UploadImg(string path, string hash)
        {
            using var fileStream = File.OpenRead(path); // путь к вашему файлу

            var content = new MultipartFormDataContent();
            content.Add(new StreamContent(fileStream), "photo_0", "photo_0.jpg");
            content.Add(new StringContent("1"), "count");
            content.Add(new StringContent(hash), "hash");

            var httpRequestMessage = new HttpRequestMessage(HttpMethod.Post, $"{url}photos/upload?upload_context=-{groupId}")
            {
                Content = content
            };
            var response = await _httpClient.SendAsync(httpRequestMessage);
            if (response.IsSuccessStatusCode)
            {
                var jsonString = await response.Content.ReadAsStringAsync();
                using var doc = JsonDocument.Parse(jsonString);
                var root = doc.RootElement;

                // Предполагается, что JSON содержит массив "photos"
                if (root.TryGetProperty("photos", out JsonElement photos) && photos.GetArrayLength() > 0)
                {
                    var firstPhoto = photos[0];
                    if (firstPhoto.TryGetProperty("pretty_id", out JsonElement prettyIdElement))
                    {
                        string prettyId = prettyIdElement.GetString();
                        Console.WriteLine($"pretty_id: {prettyId}");
                        return prettyId;
                    }
                }
               
            }
            return null;
            // jsonString - ваша JSON строка

        }
        
        public async Task Post( string path, string text = null)
        {
            var httpRequestMessage = new HttpRequestMessage(HttpMethod.Get, $"{url}club{groupId}");
            var response = await _httpClient.SendAsync(httpRequestMessage);
            int code = (int)response.StatusCode;

            Console.WriteLine(code);
            if (response.IsSuccessStatusCode)
            {
                var responseContent = await response.Content.ReadAsStringAsync();
                File.WriteAllText("web2.html", responseContent);
                string hashImg = await GetHashPostUpload(responseContent);
                string hashPost = await GetHashPost(responseContent);
                string pathImg = await UploadImg(path, hashImg);
                var content = new FormUrlEncodedContent(new[]
               {
                    new KeyValuePair<string, string>("text", text),
                    new KeyValuePair<string, string>("as_group", "on"),
                    new KeyValuePair<string, string>("horizontal_attachments", $"photo{pathImg}"),
                    new KeyValuePair<string, string>("vertical_attachments", null),
                    new KeyValuePair<string, string>("poll", "none"),
                    new KeyValuePair<string, string>("source", "none"),
                    new KeyValuePair<string, string>("geo", null),
                    new KeyValuePair<string, string>("type", "1"),
                    new KeyValuePair<string, string>("hash", hashPost),
                });
                var httpRequestMessage1 = new HttpRequestMessage(HttpMethod.Post, $"{url}wall-{groupId}/makePost")
                {
                    Content = content
                };
                var response1 = await _httpClient.SendAsync(httpRequestMessage1);
                int code1 = (int)response1.StatusCode;

                Console.WriteLine(code1);
                if (response1.IsSuccessStatusCode)
                {
                    var responseContent1 = await response1.Content.ReadAsStringAsync();
                    File.WriteAllText("web3.html", responseContent);
                }
                SaveCookies();
            }
        }
    }
}