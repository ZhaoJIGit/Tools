namespace HomeAI.Ai.Conversations;

/// <summary>
/// 保守估算：中文约 0.6 token/字，其他约 4 字符/token。
/// </summary>
public sealed class TokenEstimator : ITokenEstimator
{
    public int Estimate(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        var cjk = 0;
        var other = 0;

        foreach (var character in text)
        {
            if (IsCjk(character))
            {
                cjk++;
            }
            else
            {
                other++;
            }
        }

        return Math.Max(1, (int)Math.Ceiling(cjk * 0.6 + other / 4.0));
    }

    private static bool IsCjk(char character)
        => character is >= '\u4e00' and <= '\u9fff'
            or >= '\u3400' and <= '\u4dbf'
            or >= '\u3000' and <= '\u303f'
            or >= '\uff00' and <= '\uffef';
}
