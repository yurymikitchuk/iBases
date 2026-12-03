namespace IBases.Models;

public enum ClientConnectionSpeed
{
    Unspecified,
    Normal,
    Low
}

public static class ClientConnectionSpeedText
{
    public static string ToDisplay(ClientConnectionSpeed speed) => speed switch
    {
        ClientConnectionSpeed.Low => "Низкая",
        ClientConnectionSpeed.Normal => "Обычная",
        _ => "Выбирать при запуске"
    };
}
