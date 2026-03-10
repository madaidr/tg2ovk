using System.Text.Json;
using Telegram.Bot;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Polling;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using tg2ovk;


OvkWeb ovkClient = new OvkWeb();
await ovkClient.LoginForm();

string botToken = "1076230924:yOeNuAFSbEYLFUyTnwaRNqzkTnowQrWNWeh";
ITelegramBotClient botClient;
CancellationTokenSource cts = new();
List<long> authorizedUsers = new();
string password = "MyPass";
string authorizedUsersFile = "authorized_users.json"; // Файл для сохранения пользователей
await RunBot();
// Загружаем авторизованных пользователей при старте
async Task LoadAuthorizedUsers()
{
    try
    {
        if (File.Exists(authorizedUsersFile))
        {
            var json = await File.ReadAllTextAsync(authorizedUsersFile);
            var users = JsonSerializer.Deserialize<List<long>>(json);
            if (users != null)
            {
                authorizedUsers = users;
                Console.WriteLine($"Загружено {authorizedUsers.Count} авторизованных пользователей.");
            }
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Ошибка при загрузке пользователей: {ex.Message}");
    }
}

// Сохраняем авторизованных пользователей
async Task SaveAuthorizedUsers()
{
    try
    {
        var json = JsonSerializer.Serialize(authorizedUsers, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(authorizedUsersFile, json);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Ошибка при сохранении пользователей: {ex.Message}");
    }
}

async Task RunBot()
{
    // Загружаем авторизованных пользователей
    await LoadAuthorizedUsers();

    botClient = new TelegramBotClient(botToken);

    var receiverOptions = new ReceiverOptions
    {
        AllowedUpdates = Array.Empty<UpdateType>() // Получаем все типы обновлений
    };

    botClient.StartReceiving(
        updateHandler: HandleUpdateAsync,
        errorHandler: HandlePollingErrorAsync,
        receiverOptions: receiverOptions,
        cancellationToken: cts.Token
    );

    var me = await botClient.GetMe();
    Console.WriteLine($"Бот @{me.Username} запущен.");
    Console.WriteLine("Нажмите Enter для остановки...");
    Console.ReadLine();

    // Корректная остановка
    cts.Cancel();

    // Сохраняем пользователей при остановке
    await SaveAuthorizedUsers();
}

async Task HandleUpdateAsync(ITelegramBotClient botClient, Update update, CancellationToken cancellationToken)
{
    try
    {
        // Обрабатываем только сообщения
        if (update.Type != UpdateType.Message)
            return;

        var message = update.Message!;
        var chatId = message.Chat.Id;

        // Проверяем авторизацию для конкретного пользователя
        if (!IsUserAuthorized(chatId))
        {
            await HandleUnauthorizedUser(message);
            return;
        }

        // Обрабатываем контент для авторизованного пользователя
        await HandleAuthorizedUser(message);
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Ошибка при обработке обновления: {ex.Message}");
    }
}

bool IsUserAuthorized(long userId)
{
    return authorizedUsers.Contains(userId);
}

async Task HandleUnauthorizedUser(Message message)
{
    if (message.Type != MessageType.Text)
    {
        await botClient.SendMessage(
            message.Chat.Id,
            "❌ Для доступа необходимо ввести пароль текстовым сообщением.");
        return;
    }

    if (message.Text == password)
    {
        authorizedUsers.Add(message.Chat.Id);
        await SaveAuthorizedUsers(); // Сохраняем при добавлении нового пользователя

        await botClient.SendMessage(
            message.Chat.Id,
            "✅ Пароль верный, доступ разрешен.\nТеперь вы можете отправлять фото и изображения.");
    }
    else
    {
        await botClient.SendMessage(
            message.Chat.Id,
            "❌ Неверный пароль. Попробуйте еще раз.");
    }
}

async Task HandleAuthorizedUser(Message message)
{
    switch (message.Type)
    {
        case MessageType.Photo:
            await HandlePhotoMessage(message);
            break;
        case MessageType.Document:
            await HandleDocumentMessage(message);
            break;
        default:
            await botClient.SendMessage(
                message.Chat.Id,
                "📷 Отправьте фото или изображение в виде документа для публикации.");
            break;
    }
}

async Task HandlePhotoMessage(Message message)
{
    var chatId = message.Chat.Id;

    try
    {
        await botClient.SendMessage(chatId, "⏳ Фото получено, обрабатываю...");

        // Берем фото наибольшего качества
        var photo = message.Photo![^1];
        var fileInfo = await botClient.GetFile(photo.FileId);

        // Создаем уникальное имя файла
        var filePath = Path.Combine(Path.GetTempPath(), $"{photo.FileId}.jpg");

        // Скачиваем файл
        await using (var fileStream = System.IO.File.Create(filePath))
        {
            await botClient.DownloadFile(fileInfo.FilePath!, fileStream);
        }

        await ProcessAndSendImage(chatId, filePath);
    }
    catch (Exception ex)
    {
        await botClient.SendMessage(
            chatId,
            $"❌ Ошибка при обработке фото: {ex.Message}");
        Console.WriteLine($"Ошибка обработки фото: {ex}");
    }
}

async Task HandleDocumentMessage(Message message)
{
    var chatId = message.Chat.Id;
    var document = message.Document;

    // Проверяем, что документ является изображением
    if (document == null || !IsImageDocument(document))
    {
        await botClient.SendMessage(
            chatId,
            "❌ Пожалуйста, отправьте изображение в формате JPG, PNG или GIF.");
        return;
    }

    try
    {
        await botClient.SendMessage(chatId, "⏳ Изображение получено, обрабатываю...");

        var fileInfo = await botClient.GetFile(document.FileId);

        // Получаем расширение файла из MIME типа или имени файла
        var extension = GetFileExtension(document);
        var filePath = Path.Combine(Path.GetTempPath(), $"{document.FileId}{extension}");

        // Скачиваем файл
        await using (var fileStream = System.IO.File.Create(filePath))
        {
            await botClient.DownloadFile(fileInfo.FilePath!, fileStream);
        }

        await ProcessAndSendImage(chatId, filePath);
    }
    catch (Exception ex)
    {
        await botClient.SendMessage(
            chatId,
            $"❌ Ошибка при обработке изображения: {ex.Message}");
        Console.WriteLine($"Ошибка обработки документа: {ex}");
    }
}

async Task ProcessAndSendImage(long chatId, string filePath)
{
    try
    {
        // Отправляем через клиент OVK
        await ovkClient.Post(filePath);
        await botClient.SendMessage(chatId, "✅ Изображение успешно опубликовано!");
    }
    finally
    {
        // Удаляем временный файл в любом случае
        if (System.IO.File.Exists(filePath))
            System.IO.File.Delete(filePath);
    }
}

// Проверяем, является ли документ изображением
bool IsImageDocument(Document document)
{
    var mimeType = document.MimeType?.ToLower();
    var fileName = document.FileName?.ToLower();

    var imageMimeTypes = new[] { "image/jpeg", "image/jpg", "image/png", "image/gif", "image/bmp" };
    var imageExtensions = new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp" };

    // Проверяем по MIME типу
    if (!string.IsNullOrEmpty(mimeType) && imageMimeTypes.Contains(mimeType))
        return true;

    // Проверяем по расширению файла
    if (!string.IsNullOrEmpty(fileName) && imageExtensions.Any(ext => fileName.EndsWith(ext)))
        return true;

    return false;
}

// Получаем расширение файла
string GetFileExtension(Document document)
{
    if (!string.IsNullOrEmpty(document.FileName))
    {
        var extension = Path.GetExtension(document.FileName);
        if (!string.IsNullOrEmpty(extension))
            return extension;
    }

    // Если имени файла нет, определяем по MIME типу
    return document.MimeType?.ToLower() switch
    {
        "image/jpeg" or "image/jpg" => ".jpg",
        "image/png" => ".png",
        "image/gif" => ".gif",
        "image/bmp" => ".bmp",
        _ => ".jpg" // расширение по умолчанию
    };
}

Task HandlePollingErrorAsync(ITelegramBotClient botClient, Exception exception, CancellationToken cancellationToken)
{
    var errorMessage = exception switch
    {
        ApiRequestException apiRequestException
            => $"Telegram API Error:\n[{apiRequestException.ErrorCode}]\n{apiRequestException.Message}",
        _ => exception.ToString()
    };

    Console.WriteLine($"Ошибка поллинга: {errorMessage}");

    // Задержка перед повторным подключением при сбоях сети
    if (exception is RequestException)
        Thread.Sleep(TimeSpan.FromSeconds(2));

    return Task.CompletedTask;
}





//await ovkClient.Post(@"C:\Users\user\Downloads\photo_2025-11-06_18-31-25.jpg");   

//await ovkClient.LoginForm();
// <input type="hidden" name="hash" value="d3f6a5378f36659ea656d6a5801d7abd11a11104587780f5682c21bc6d47240b#685b5062">

