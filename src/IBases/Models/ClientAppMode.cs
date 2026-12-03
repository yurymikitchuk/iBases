namespace IBases.Models;

/// <summary>v8i App= values for client launch mode.</summary>
public enum ClientAppMode
{
    Auto,
    ThinClient,
    ThickClient,
    WebClient
}

public static class ClientAppModeText
{
    public static string ToDisplay(ClientAppMode mode) => mode switch
    {
        ClientAppMode.ThinClient => "Тонкий клиент",
        ClientAppMode.ThickClient => "Толстый клиент",
        ClientAppMode.WebClient => "Веб-клиент",
        _ => "Автоматически"
    };
}
