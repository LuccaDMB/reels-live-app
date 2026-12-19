# Reels Live App (Instagram)

Este projeto agora tem **duas versões** na mesma pasta:

1. **Versão Web / GitHub Pages (`docs/`)** — funciona **direto no navegador (celular ou PC)**, **sem servidor e sem extensão**!
   - Usa **WebRTC (PeerJS)** para conectar espectadores direto ao navegador do host em tempo real.
   - Usa embeds oficiais do **Tenor** para os GIFs `GEM ALARM` e `GEM ALERT`.
   - Gera **link copiável + QR Code** para amigos entrarem pelo celular.
   - **Nota:** o GitHub Pages hospeda apenas arquivos estáticos (HTML/CSS/JS) — ele não executa backend C#. Por isso a versão em `docs/` foi feita para rodar 100% no navegador com conexão P2P.
2. **Versão App Local (`Program.cs` + `wwwroot/` + `extension/`)** — roda no PC do host em `http://localhost:5150` com:
   - Detecção automática do Instagram Reel via extensão Chrome/Brave/Edge (`extension/`).
   - Comando `SKIP` automático na aba do Instagram.
   - Opção de abrir **MS Paint + YouTube reais lado a lado no Windows** (`scripts/launch_pause_windows.ps1`).

## Publicar no GitHub Pages

1. Crie um repositório no GitHub (ex.: `reels-live-app`).
2. Nesta pasta (`C:\Users\Admin\.gemini\antigravity\scratch\ReelsLiveApp`), execute:
   ```powershell
   git remote add origin https://github.com/SEU-USUARIO/reels-live-app.git
   git push -u origin main
   ```
3. No GitHub, abra **Settings → Pages → Source: GitHub Actions** (o workflow `.github/workflows/deploy-pages.yml` publica automaticamente a pasta `docs/`).
   - *Alternativa:* em **Settings → Pages**, escolha **Deploy from a branch → `main` → `/docs`**.
4. Depois de publicado:
   - **Host:** `https://SEU-USUARIO.github.io/reels-live-app/host.html`
   - **Overlay (OBS/tela cheia):** `https://SEU-USUARIO.github.io/reels-live-app/overlay.html`
   - **Celular / Espectadores:** use o link ou QR Code gerado no `host.html` (`?room=REELS-XXXX`).

---

## Recursos (ambas as versões)

- **Detecção automática do Reel atual (PC do host)** via extensão Chrome/Brave/Edge (`extension/`), lendo o link do Instagram (`/reel/...` ou `/reels/...`), `@autor` e legenda quando visível. Também há campo manual no `/host`.
- **Skipar Reels** — exige **metade de quem está assistindo** (`Math.ceil(espectadores / 2)`). Quando atingido, reseta os votos e envia comando de próximo Reel para a aba do Instagram via extensão (`Avançar` / `ArrowDown` / scroll).
- **PRO MAX** — dispara imediatamente (com cooldown configurável pelo host): toca **sirene atômica** sintetizada em Web Audio API e exibe os dois GIFs solicitados (`GEM ALARM` e `GEM ALERT`) em tela cheia no `/overlay`.
- **Solicitar Pausa** — espectador informa **razão/justificativa** + **tempo solicitado**. A justificativa é **enviada exclusivamente ao HOST** (nunca aparece no estado público dos espectadores).
- **PAUSA NOS REELS!!!** — quando o host aprova, pode escolher:
  - **Overlay (`/overlay`)**: tela dividida fiel ao print enviado — YouTube `"Let's twist again" - Chubby Checker` (`q1X43lcU7Ck`) à esquerda + réplica do MS Paint dark mode com `PAUSA NOS REELS!!!` à direita.
  - **Windows real (YT + Paint)**: script PowerShell (`scripts/launch_pause_windows.ps1`) que gera a imagem `PAUSA NOS REELS!!!`, abre o MS Paint à direita e o navegador com `"Let's twist again"` à esquerda.
  - **Ambos**.

## Como iniciar

1. Execute `iniciar.bat` (ou rode `dotnet run --no-launch-profile` dentro desta pasta).
2. Abra:
   - **Painel do Host (somente no seu PC):** `http://localhost:5150/host`
   - **Tela / Overlay da Live (OBS ou tela cheia):** `http://localhost:5150/overlay` (adicione `?obs=1` no OBS para ocultar o botão de som)
   - **Link dos espectadores:** `http://<SEU-IP-LAN>:5150/` (ou exponha a porta `5150` via Cloudflare Tunnel / ngrok)
3. Clique em **Ativar Áudio** no `/overlay` e no `/host` para liberar a sirene atômica e a música.

## Instalar a extensão do Instagram (Chrome / Brave / Edge)

1. Abra `brave://extensions` ou `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação** e selecione a pasta `extension/` deste projeto.
4. Abra o Instagram Reels normalmente — o Reel atual aparecerá automaticamente no `/host` e para os espectadores!

## Segurança de acesso

- `/host`, `/overlay` e todos os endpoints `/api/host/*` (incluindo as justificativas de pausa) aceitam requisições **apenas de `localhost` / `127.0.0.1`**.
- Espectadores em outros dispositivos da rede ou via túnel só acessam `/`, votação de Skip, PRO MAX e envio da própria solicitação de pausa.
