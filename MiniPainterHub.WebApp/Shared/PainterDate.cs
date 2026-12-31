using System;
using System.Globalization;

namespace MiniPainterHub.WebApp.Shared;

public static class PainterDate
{
    public static string List(DateTime value)
    {
        var local = value.ToLocalTime();
        return local.ToString(local.Year == DateTime.Now.Year ? "d MMM" : "d MMM yyyy", CultureInfo.InvariantCulture);
    }

    public static string Full(DateTime value) =>
        value.ToLocalTime().ToString("d MMM yyyy", CultureInfo.InvariantCulture);
}
