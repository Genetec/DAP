// Copyright 2026 Genetec Inc.
// Licensed under the Apache License, Version 2.0

namespace Genetec.Dap.CodeSamples.Models;

using System;
using System.Globalization;

internal static class ParameterValue
{
    private static readonly string[] s_dateFormats =
    [
        "yyyy-MM-dd",
        "yyyy-MM-dd'T'HH:mmK",
        "yyyy-MM-dd'T'HH:mm:ssK",
        "yyyy-MM-dd'T'HH:mm:ss.FFFFFFFK"
    ];

    // Compiler metadata can include numeric types absent from the hosted execution context.
    public static bool Supports(Type type)
    {
        return type == typeof(int) || type == typeof(double) || type == typeof(bool)
            || type == typeof(string) || type == typeof(Guid) || type == typeof(DateTime);
    }

    public static string Format(object value) => value switch
    {
        DateTime date => date.ToString("O", CultureInfo.InvariantCulture),
        double number => number.ToString("G17", CultureInfo.InvariantCulture),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)
    };

    public static object Parse(Type type, string text)
    {
        if (type == typeof(string))
            return text;

        if (type == typeof(Guid))
            return Guid.TryParse(text, out Guid id) ? id : null;

        if (type == typeof(int))
            return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) ? number : null;

        if (type == typeof(double))
            return double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : null;

        if (type == typeof(DateTime))
        {
            return DateTime.TryParseExact(text, s_dateFormats, CultureInfo.InvariantCulture,
                DateTimeStyles.RoundtripKind, out DateTime date) ? date : null;
        }

        return null;
    }

    public static string ErrorMessage(Type type) => type switch
    {
        _ when type == typeof(DateTime) => "Enter a date such as 2026-01-31 or 2026-01-31T14:30:00Z.",
        _ when type == typeof(double) => "Enter a number such as 1.5. Use a period for decimals.",
        _ when type == typeof(Guid) => "Enter a valid GUID.",
        _ => "Enter a 32-bit integer."
    };
}
