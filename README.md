# EchoStatus

Aplicativo nativo para Windows (.NET Framework 4.8 + WinRT SMTC) que exibe as letras sincronizadas da musica em reproducao no seu status personalizado do Discord, com painel colorido no CMD, multiplas contas, segundo plano, visual personalizavel e historico de mudancas.

## Funcionalidades principais

1. **Gerenciador de Contas no CMD (`src/CmdSetup.cs`):**
   - **`[1] Login`**: entra pelo nome da conta registrada.
   - **`[2] Register`**: cadastra conta informando apenas nome (sem duplicar nomes existentes) e Discord User Token.
   - **`[3] Remover`**: apaga uma conta salva pelo nome.
   - **`[4] Config`**: personalizacao visual, fechamento direto, temporizador, modo stealth e extras do status.
   - **`[5] Changelog`**: exibe no CMD tudo o que foi adicionado, alterado e removido.
2. **Painel ao vivo e controles no CMD (`src/ConsoleUi.cs`, `src/Program.cs`):**
   - **`[P]` Pausar / Retomar** diretamente no CMD.
   - **`[B]` Segundo plano** (icone na bandeja ou totalmente oculto no Modo Stealth).
   - **`[T]` Trocar conta** | **`[C]` Config** | **`[0]` Sair**.
   - Exibe **contador de reproducoes (`Ouvida: Xx`)**, barra de progresso e letras estilo karaoke.
   - **Protecao de status ativo:** antes de iniciar o envio, verifica se voce ja tem um status proprio no Discord; se tiver, avisa em uma janela (`MessageBox`) e nao apaga seu status.
3. **Extras no Status do Discord (`src/StatusFormatter.cs`, `src/PlayHistory.cs`):**
   - Simulador de visualizador de audio (`ılıll`), contador de reproducoes (`[Nx]`) e hora/fuso horario local (`UTC`), todos configuraveis no menu `[4] Config`.
4. **Segundo plano, Modo Stealth e Fechamento (`src/BackgroundLauncher.cs`, `src/TrayHost.cs`):**
   - Ao clicar **`X`** ou apertar **`0`**, pergunta **"Você quer deixar em segundo plano?"** (`Sim`/`Não`), a menos que **Fechamento direto** (`[11]`) esteja ativo.
   - **Temporizador de pausa automatica (`[12]`):** pausa automaticamente apos os minutos configurados.
   - **Modo Stealth (`[13]`):** oculta ate o icone da bandeja (para fechar nesse modo, use o Gerenciador de Tarefas ou `EchoStatus.exe --stop`).
5. **Diagnostico e Historico (`src/ErrorLogger.cs`, `CHANGELOG.md`, `changelog.ps1`):**
   - Erros sao registrados em `%APPDATA%\EchoStatus\errors.log`.
   - Veja ou adicione entradas de historico com `.\changelog.ps1`.

## Como compilar e testar

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\tests\run-tests.ps1
```

Saida: `dist\EchoStatus.exe`

> **Aviso sobre Termos de Serviço:** o uso de um *user token* pessoal para automatizar status continua contra os Termos de Serviço do Discord. Use por sua conta e risco.
