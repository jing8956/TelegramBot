# Message template configuration

The application optionally reads `/etc/jing8956/telegram_bot.ini` at startup. If the file is absent, the built-in configuration defaults remain in effect.

There are three ways to provide message templates:

1. **Environment variables**: provide the template text directly. This is the recommended approach for Docker and Kubernetes.
2. **Template files**: configure paths in the optional INI file. This is useful when templates are long or maintained as separate files.
3. **Built-in defaults**: if neither a template environment variable nor a template file is available, the original message text is used.

For each template, the precedence is **environment variable content > configured template file > built-in message**.

## Fixed ping response

The private-chat `ping` command always replies with the fixed text `pong`. It is not configurable and has no message template.

## Environment variables

Use the `MessageTemplateContents__` prefix followed by the template name. The double underscore represents a configuration section separator in .NET.

For example:

- `MessageTemplateContents__NewMemberSuccess`
- `MessageTemplateContents__NewMemberChallenge`

The value is the complete message template, not a file path. Multi-line values are supported. Templates use the same placeholders and Telegram MarkdownV2 rules as file-based templates.

### Docker Compose

```yaml
services:
  telegram-bot:
    image: jing8956/telegrambot:latest
    environment:
      MessageTemplateContents__NewMemberSuccess: |
        🎉 欢迎 [{{name}}](tg://user?id={{userId}}) 加入群组！
      MessageTemplateContents__NewMemberChallenge: |
        👋 欢迎 [{{spoilerName}}](tg://user?id={{userId}})！
        请完成验证。
```

### Kubernetes

Create a ConfigMap and import its keys as environment variables:

```yaml
apiVersion: v1
kind: ConfigMap
metadata:
  name: telegram-bot-templates
data:
  MessageTemplateContents__NewMemberSuccess: |
    🎉 欢迎 {{name}} 加入群组！
  MessageTemplateContents__NewMemberChallenge: |
    👋 欢迎 {{name}}！
    请完成验证。
---
apiVersion: apps/v1
kind: Deployment
metadata:
  name: telegram-bot
spec:
  template:
    spec:
      containers:
        - name: telegram-bot
          image: jing8956/telegrambot:latest
          envFrom:
            - configMapRef:
                name: telegram-bot-templates
```

Environment variables are read at process startup. Updating a ConfigMap does not update the environment of an already running container; restart the Pod to apply changes.

## INI settings and template files

Copy `telegram_bot.ini.example` to `/etc/jing8956/telegram_bot.ini` to customize template paths. The default template directory is `/etc/jing8956/telegram_bot.d`; the Docker image includes the default templates from `Templates/` in that directory.

- `[Paths] MessageTemplateDirectory`: base directory used for relative template paths. Defaults to `/etc/jing8956/telegram_bot.d`.
- `[MessageTemplates]`: optional path for each template. If omitted, the corresponding default filename is used.

| Setting | Default file |
| --- | --- |
| `NewMemberChallenge` | `new-member-challenge.txt` |
| `NewMemberBanNotice` | `new-member-ban-notice.txt` |
| `NewMemberSuccess` | `new-member-success.txt` |
| `NewMemberError` | `new-member-error.txt` |
| `LeftMemberChallenge` | `left-member-challenge.txt` |
| `LeftMemberBanNotice` | `left-member-ban-notice.txt` |
| `LeftMemberSuccess` | `left-member-success.txt` |
| `LeftMemberNotMemberNotice` | `left-member-not-member-notice.txt` |
| `LeftMemberError` | `left-member-error.txt` |
| `StickerSetNameError` | `sticker-set-name-error.txt` |
| `StickerDownloadProgress` | `sticker-download-progress.txt` |
| `StickerUploadProgress` | `sticker-upload-progress.txt` |
| `StickerDownloadError` | `sticker-download-error.txt` |
| `StickerReplayError` | `sticker-replay-error.txt` |

Template paths may be absolute or relative. Relative paths are combined directly with `MessageTemplateDirectory`; absolute paths are used as-is. Relative paths are not restricted to remain inside the template directory.

If a template file does not exist, the original built-in message is used, unless an environment variable supplies the template content.

## Placeholders

Templates use literal double-brace placeholders. Available placeholders depend on the message; examples include:

- `{{spoilerName}}`, `{{name}}`, `{{userId}}`
- `{{delay}}`, `{{duration}}`
- `{{current}}`, `{{total}}`
- `{{error}}`

Keep Telegram MarkdownV2 markup and escaping valid when editing message content. Template files are UTF-8 text files.

All template content is loaded once during application startup. Changes made while the process is running take effect after restart.
