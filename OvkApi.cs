using System;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Collections.Generic;
using Newtonsoft.Json;
using System.Net.Http.Headers;

public class OVkApi
{
    private readonly HttpClient _httpClient;
    private readonly string _apiBaseUrl;
    private readonly string _tokenPath;

    public string AccessToken { get; private set; }
    public string Login { get; set; }
    public string Password { get; set; }

    public OVkApi(string baseUrl, string login = "", string password = "", string tokenPath = "token.json")
    {
        _httpClient = new HttpClient();
        _apiBaseUrl = baseUrl.TrimEnd('/');
        _tokenPath = tokenPath;
        Login = login;
        Password = password;
        _httpClient.Timeout = TimeSpan.FromSeconds(60);
    }

    public async Task<ApiResult<bool>> AuthorizeAsync(string clientName = "OpenVkApi Client")
    {
        if (File.Exists(_tokenPath))
        {
            try
            {
                string fileStr = await File.ReadAllTextAsync(_tokenPath);
                var tokenFile = JsonConvert.DeserializeObject<AuthResponse>(fileStr);

                if (!string.IsNullOrEmpty(tokenFile?.AccessToken))
                {
                    AccessToken = tokenFile.AccessToken;
                    Console.WriteLine("Токен загружен из файла");
                    return ApiResult<bool>.Success1(true);
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"Ошибка загрузки токена: {ex.Message}");
            }
        }

        if (string.IsNullOrEmpty(Login) || string.IsNullOrEmpty(Password))
        {
            return ApiResult<bool>.Failure("Логин и пароль обязательны для авторизации");
        }

        try
        {
            var parameters = new Dictionary<string, string>
            {
                ["username"] = Login,
                ["password"] = Password,
                ["grant_type"] = "password"
            };

            if (!string.IsNullOrEmpty(clientName))
            {
                parameters["client_name"] = clientName;
            }

            var requestUrl = $"{_apiBaseUrl}/token";
            var content = new FormUrlEncodedContent(parameters);

            Console.WriteLine($"Запрос авторизации: {requestUrl}");

            var response = await _httpClient.PostAsync(requestUrl, content);

            if (!response.IsSuccessStatusCode)
            {
                var errorContent = await response.Content.ReadAsStringAsync();
                return ApiResult<bool>.Failure($"Ошибка авторизации: {response.StatusCode} - {errorContent}");
            }

            string json = await response.Content.ReadAsStringAsync();
            await File.WriteAllTextAsync(_tokenPath, json);

            var tokenResponse = JsonConvert.DeserializeObject<AuthResponse>(json);

            if (string.IsNullOrEmpty(tokenResponse?.AccessToken))
            {
                return ApiResult<bool>.Failure("Токен не получен в ответе");
            }

            AccessToken = tokenResponse.AccessToken;
            Console.WriteLine("Авторизация успешна");
            return ApiResult<bool>.Success1(true);
        }
        catch (Exception ex)
        {
            return ApiResult<bool>.Failure($"Ошибка авторизации: {ex.Message}");
        }
    }

    public async Task<ApiResult<string>> PostToGroupAsync(int groupId, string message, string imagePath)
    {
        if (string.IsNullOrEmpty(AccessToken))
            return ApiResult<string>.Failure("Требуется авторизация. Сначала вызовите AuthorizeAsync.");

        if (!File.Exists(imagePath))
            return ApiResult<string>.Failure($"Изображение не найдено: {imagePath}");

        try
        {
            Console.WriteLine("Получение сервера для загрузки...");
            var uploadServerResult = await GetOwnerPhotoUploadServerAsync(groupId);
            if (!uploadServerResult.Success)
                return ApiResult<string>.Failure($"Ошибка получения сервера загрузки: {uploadServerResult.Error}");

            Console.WriteLine($"URL для загрузки: {uploadServerResult.Data}");

            Console.WriteLine("Загрузка изображения...");
            var uploadResult = await UploadPhotoToServerAsync(uploadServerResult.Data, imagePath);
            if (!uploadResult.Success)
                return ApiResult<string>.Failure($"Ошибка загрузки изображения: {uploadResult.Error}");

            Console.WriteLine($"Результат загрузки: Server={uploadResult.Data.Server}, Photo={uploadResult.Data.Photo}, Hash={uploadResult.Data.Hash}");

            Console.WriteLine("Сохранение фото на стене...");
            var saveResult = await SaveWallPhotoAsync(
                uploadResult.Data.Server,
                uploadResult.Data.Photo,
                uploadResult.Data.Hash,
                groupId
            );
            if (!saveResult.Success)
                return ApiResult<string>.Failure($"Ошибка сохранения фото: {saveResult.Error}");

            string attachment = $"photo{saveResult.Data.Response[0].OwnerId}_{saveResult.Data.Response[0].Id}";
            Console.WriteLine($"Вложение: {attachment}");

            Console.WriteLine("Публикация поста...");
            var postResult = await MakeWallPostAsync(groupId, message, attachment);
            if (!postResult.Success)
                return ApiResult<string>.Failure($"Ошибка публикации поста: {postResult.Error}");

            return ApiResult<string>.Success1(postResult.Data);
        }
        catch (Exception ex)
        {
            return ApiResult<string>.Failure($"Неожиданная ошибка: {ex.Message}");
        }
    }

    private async Task<ApiResult<string>> GetOwnerPhotoUploadServerAsync(int groupId)
    {
        try
        {
            var parameters = new Dictionary<string, string>
            {
                ["owner_id"] = (-Math.Abs(groupId)).ToString(), // Для групп используем отрицательный ID
                ["access_token"] = AccessToken
            };

            var response = await ApiRequestAsync("photos.getOwnerPhotoUploadServer", parameters);
            var jsonResponse = JsonConvert.DeserializeObject<UploadServerResponse>(response);

            if (jsonResponse?.Response == null || string.IsNullOrEmpty(jsonResponse.Response.UploadUrl))
            {
                return ApiResult<string>.Failure("Неверный ответ от photos.getOwnerPhotoUploadServer");
            }

            return ApiResult<string>.Success1(jsonResponse.Response.UploadUrl);
        }
        catch (Exception ex)
        {
            return ApiResult<string>.Failure($"GetOwnerPhotoUploadServer error: {ex.Message}");
        }
    }

    private async Task<ApiResult<UploadResponse>> UploadPhotoToServerAsync(string uploadUrl, string imagePath)
    {
        try
        {
            using var content = new MultipartFormDataContent("----WebKitFormBoundary" + DateTime.Now.Ticks.ToString("x"));
            using var imageStream = File.OpenRead(imagePath);

            // Проверка размера файла
            if (imageStream.Length > 10 * 1024 * 1024) // 10MB
                return ApiResult<UploadResponse>.Failure("Размер файла превышает 10MB");

            var imageContent = new StreamContent(imageStream);

            // Определение Content-Type по расширению файла [citation:1]
            var extension = Path.GetExtension(imagePath).ToLower();
            var contentType = extension switch
            {
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                ".gif" => "image/gif",
                ".bmp" => "image/bmp",
                _ => "application/octet-stream"
            };

            imageContent.Headers.ContentType = new MediaTypeHeaderValue(contentType);

            // Важно: используем "photo" как имя параметра [citation:1]
            content.Add(imageContent, "photo", Path.GetFileName(imagePath));

            Console.WriteLine($"Загрузка на: {uploadUrl}");
            Console.WriteLine($"Файл: {imagePath}, Размер: {imageStream.Length} байт, Тип: {contentType}");

            var response = await _httpClient.PostAsync(uploadUrl, content);
            var responseContent = await response.Content.ReadAsStringAsync();

            Console.WriteLine($"Ответ сервера: {response.StatusCode} - {responseContent}");

            if (!response.IsSuccessStatusCode)
            {
                return ApiResult<UploadResponse>.Failure($"Сервер вернул ошибку: {response.StatusCode}. Ответ: {responseContent}");
            }

            var uploadResponse = JsonConvert.DeserializeObject<UploadResponse>(responseContent);

            if (uploadResponse == null || string.IsNullOrEmpty(uploadResponse.Server))
            {
                return ApiResult<UploadResponse>.Failure("Неверный ответ после загрузки");
            }

            return ApiResult<UploadResponse>.Success1(uploadResponse);
        }
        catch (Exception ex)
        {
            return ApiResult<UploadResponse>.Failure($"Upload error: {ex.Message}");
        }
    }

    private async Task<ApiResult<SaveWallPhotoResponse>> SaveWallPhotoAsync(string server, string photo, string hash, int groupId)
    {
        try
        {
            var parameters = new Dictionary<string, string>
            {
                ["server"] = server,
                ["photo"] = photo,
                ["hash"] = hash,
                ["owner_id"] = (-Math.Abs(groupId)).ToString(), // Для групп используем отрицательный ID
                ["access_token"] = AccessToken
            };

            var response = await ApiRequestAsync("photos.saveWallPhoto", parameters);
            var saveResponse = JsonConvert.DeserializeObject<SaveWallPhotoResponse>(response);

            if (saveResponse?.Response == null || saveResponse.Response.Count == 0)
            {
                return ApiResult<SaveWallPhotoResponse>.Failure("Неверный ответ от photos.saveWallPhoto");
            }

            return ApiResult<SaveWallPhotoResponse>.Success1(saveResponse);
        }
        catch (Exception ex)
        {
            return ApiResult<SaveWallPhotoResponse>.Failure($"SaveWallPhoto error: {ex.Message}");
        }
    }

    private async Task<ApiResult<string>> MakeWallPostAsync(int groupId, string message, string attachments)
    {
        try
        {
            if (string.IsNullOrEmpty(message) && string.IsNullOrEmpty(attachments))
            {
                return ApiResult<string>.Failure("Сообщение и вложения не могут быть одновременно пустыми");
            }

            var parameters = new Dictionary<string, string>
            {
                ["owner_id"] = (-Math.Abs(groupId)).ToString(), // Отрицательный ID для групп
                ["from_group"] = "1",
                ["access_token"] = AccessToken
            };

            if (!string.IsNullOrEmpty(message))
            {
                parameters["message"] = message;
            }

            if (!string.IsNullOrEmpty(attachments))
            {
                parameters["attachments"] = attachments;
            }

            var response = await ApiRequestAsync("wall.post", parameters);
            return ApiResult<string>.Success1(response);
        }
        catch (Exception ex)
        {
            return ApiResult<string>.Failure($"MakeWallPost error: {ex.Message}");
        }
    }

    private async Task<string> ApiRequestAsync(string methodName, Dictionary<string, string> parameters)
    {
        var queryString = await new FormUrlEncodedContent(parameters).ReadAsStringAsync();
        var url = $"{_apiBaseUrl}/method/{methodName}?{queryString}";

        Console.WriteLine($"API запрос: {url}");

        var response = await _httpClient.GetAsync(url);

        if (!response.IsSuccessStatusCode)
        {
            var errorContent = await response.Content.ReadAsStringAsync();
            throw new HttpRequestException($"API запрос завершился ошибкой: {response.StatusCode} - {errorContent}");
        }

        return await response.Content.ReadAsStringAsync();
    }
}

// Исправленный класс ApiResult<T>
public class ApiResult<T>
{
    public bool Success { get; }
    public T Data { get; }
    public string Error { get; }

    private ApiResult(bool success, T data, string error)
    {
        Success = success;
        Data = data;
        Error = error;
    }

    public static ApiResult<T> Success1(T data) => new ApiResult<T>(true, data, null);
    public static ApiResult<T> Failure(string error) => new ApiResult<T>(false, default(T), error);
}

// Модели данных
public class AuthResponse
{
    [JsonProperty("access_token")]
    public string AccessToken { get; set; }

    [JsonProperty("token_type")]
    public string TokenType { get; set; }

    [JsonProperty("expires_in")]
    public int ExpiresIn { get; set; }

    [JsonProperty("user_id")]
    public string UserId { get; set; }
}

public class UploadServerResponse
{
    [JsonProperty("response")]
    public UploadServerData Response { get; set; }
}

public class UploadServerData
{
    [JsonProperty("upload_url")]
    public string UploadUrl { get; set; }
}

public class UploadResponse
{
    [JsonProperty("server")]
    public string Server { get; set; }

    [JsonProperty("photo")]
    public string Photo { get; set; }

    [JsonProperty("hash")]
    public string Hash { get; set; }
}

public class SaveWallPhotoResponse
{
    [JsonProperty("response")]
    public List<PhotoData> Response { get; set; } = new();
}

public class PhotoData
{
    [JsonProperty("id")]
    public long Id { get; set; }

    [JsonProperty("owner_id")]
    public long OwnerId { get; set; }
}