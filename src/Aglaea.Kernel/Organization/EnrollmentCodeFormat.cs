using System.Security.Cryptography;

namespace Aglaea.Kernel.Organization;

/// <summary>
/// 注册码的生成与格式化。
/// </summary>
/// <remarks>
/// 注册码需要在教室电脑上手动输入，因此只使用不易混淆的字符（不含 0、O、1、I、L），
/// 由 8 个字符组成，展示为 <c>XXXX-XXXX</c>。输入时忽略大小写、空白与连字符。
/// </remarks>
public static class EnrollmentCodeFormat
{
    /// <summary>
    /// 注册码使用的字符。
    /// </summary>
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    /// <summary>
    /// 注册码长度（不含分隔符）。
    /// </summary>
    public const int Length = 8;

    /// <summary>
    /// 生成一个随机注册码（规范化形式）。
    /// </summary>
    public static string Generate() => RandomNumberGenerator.GetString(Alphabet, Length);

    /// <summary>
    /// 将用户输入的注册码规范化。输入不是有效的注册码时返回 <c>null</c>。
    /// </summary>
    public static string? Normalize(string? input)
    {
        if (input == null)
        {
            return null;
        }

        var normalized = string.Concat(input.Where(c => !char.IsWhiteSpace(c) && c != '-')).ToUpperInvariant();
        return normalized.Length == Length && normalized.All(Alphabet.Contains) ? normalized : null;
    }

    /// <summary>
    /// 将规范化的注册码格式化为 <c>XXXX-XXXX</c>。
    /// </summary>
    public static string Format(string code) =>
        code.Length == Length ? $"{code[..(Length / 2)]}-{code[(Length / 2)..]}" : code;
}
