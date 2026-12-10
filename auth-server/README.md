# EchoStatus Auth & Email Server

Backend completo de autenticação, UIDs sequenciais (UID `0` = Dono), invites hexadecimais de 48 caracteres (`a271447f1508925e253f08e6717bbce44e23203278269fda`), vínculo por HWID (`Lembre de mim`) e verificação por código de 6 dígitos no e-mail.

## Opção 1 — Rodar em Node.js (PC, VPS ou Túnel Cloudflare)

1. Copie `.env.example` para `.env`:
   - Configure `ECHO_MAIL_MODE=smtp` (ex.: Gmail com 2FA + Senha de App em `smtp.gmail.com:465`) **ou** `ECHO_MAIL_MODE=resend` + `ECHO_RESEND_API_KEY`.
   - Opcionalmente defina `ECHO_OWNER_USERNAME`, `ECHO_OWNER_EMAIL` e `ECHO_OWNER_PASSWORD` (ou crie o UID `0` direto pela tela inicial do app na primeira execução).
2. Inicie sem instalar dependências externas:
   ```powershell
   node server.mjs
   ```
3. Para testar localmente sem SMTP real ainda, use `ECHO_MAIL_MODE=mailbox`.

## Opção 2 — Subir 24/7 Grátis no Cloudflare Workers + D1 + Resend

1. Crie o banco D1 e aplique o schema:
   ```powershell
   npx wrangler d1 create echostatus-auth-db
   npx wrangler d1 execute echostatus-auth-db --file=./schema.sql
   ```
2. Cole o `database_id` em `wrangler.toml`, configure os segredos:
   ```powershell
   npx wrangler secret put ECHO_TOKEN_SECRET
   npx wrangler secret put RESEND_API_KEY
   npx wrangler deploy
   ```
3. Cole a URL `https://echostatus-auth.<seu-subdominio>.workers.dev` na configuração do servidor Auth do EchoStatus.

## Auto-Update para todos os usuários

Você tem duas formas para que os loaders enviados aos amigos atualizem sozinhos:
1. **Via GitHub Releases:** defina `ECHO_UPDATE_GITHUB_REPO=seuusuario/seurepo` no servidor Auth (ou informe `seuusuario/seurepo` no app) e publique a release contendo `EchoStatusDesktop.zip` + `EchoStatus.exe` (com o arquivo `.sha256` gerado automaticamente em `dist\`).
2. **Direto pelo Servidor Auth (sem GitHub):** crie a pasta `auth-server/updates/`, coloque `manifest.json` (`{"version":"2.9.0","notes":"Novidades"}`) junto com `EchoStatusDesktop.zip` / `EchoStatus.exe` gerados em `dist\` e todo cliente conectado ao servidor baixa e aplica com verificação SHA-256 automática.

