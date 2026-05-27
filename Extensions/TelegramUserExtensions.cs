using System.Buffers;
using System.Text;
using Telegram.Bot.Types;

namespace TelegramBot.Extensions;

internal static class TelegramUserExtensions
{
    private static readonly SearchValues<char> _enscapeChars = SearchValues.Create([
        '\\', '`', '_', '*', '[', ']', '(', ')', '~', '`', '>', '#', '+', '-', '=', '|', '{', '}', '.', '!'
    ]);

    extension(User user)
    {
        /// <summary>
        /// 生成包含用户姓名的字符串，并对特定字符进行转义。
        /// </summary>
        /// <remarks>
        /// 该方法会对用户姓名中的特定字符进行转义，以防止 spam 用户名对 MarkdownV2 格式注入攻击。
        /// </remarks>
        /// <returns>包含转义后用户姓名的 StringBuilder 实例。</returns>
        public StringBuilder GetName()
        {
            var builder = new StringBuilder(user.FirstName);

            if (user.LastName is not null)
            {
                builder.Append($" {user.LastName}");
            }

            for (int i = 0; i < builder.Length; i++)
            {
                if (_enscapeChars.Contains(builder[i]))
                {
                    builder.Insert(i++, '\\');
                }
            }

            return builder;
        }

        /// <summary>
        /// 生成一个带有剧透遮罩的名字。
        /// </summary>
        /// <remarks>
        /// 为了防止 spam 账户的用户名被直接显示在群聊中，生成一个带有剧透遮罩的名字。
        /// 只显示用户名的前一个字符和最后一个字符，其他字符都被剧透遮罩包裹起来。
        /// </remarks>
        /// <returns></returns>
        public StringBuilder GetSpoilerName()
        {
            var builder = GetName(user);

            if (builder.Length <= 2) return builder;

            if (builder[0] == '\\' || char.IsSurrogatePair(builder[0], builder[1]))
            {
                if (builder.Length == 3) return builder;

                if (_enscapeChars.Contains(builder[^1])
                    || char.IsSurrogatePair(builder[^2], builder[^1]))
                {
                    if (builder.Length == 4) return builder;

                    builder.Insert(2, "||");
                    builder.Insert(builder.Length - 2, "||");
                }
                else
                {
                    builder.Insert(2, "||");
                    builder.Insert(builder.Length - 1, "||");
                }

            }
            else
            {
                if (_enscapeChars.Contains(builder[^1])
                    || char.IsSurrogatePair(builder[^2], builder[^1]))
                {
                    if (builder.Length == 3) return builder;

                    builder.Insert(1, "||");
                    builder.Insert(builder.Length - 2, "||");
                }
                else
                {
                    builder.Insert(1, "||");
                    builder.Insert(builder.Length - 1, "||");
                }
            }

            return builder;
        }
    }
}
