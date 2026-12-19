# Reels Live Overlay (app de bandeja para espectadores)

App nativo e leve para **espectadores** que assistem pelo Discord/TeamSpeak (ou qualquer chamada de tela): mostra o mesmo dock de botões da extensão do espectador, fixo na borda direita da tela, com ícone na bandeja do Windows (perto do relógio).

- **Download (portátil, sem instalação):** [`dist/ReelsLiveOverlay.exe`](dist/ReelsLiveOverlay.exe) (~0,5 MB)
- **Só espectador:** não transmite tela, não abre abas, não controla o Instagram. Ele apenas conecta ao host (mesmo protocolo PeerJS da extensão/web espectador) e mostra os botões.
- **Começa escondido:** o dock só aparece quando o host aperta **Começar Reels** e some quando o host encerra. Não precisa abrir nada além do `.exe`.
- **Ícone:** bola azul brilhante (`app-icon.png`), usada no ícone da bandeja e do executável.

## Como usar

1. Dê dois cliques em `ReelsLiveOverlay.exe` (não precisa instalar). Ele aparece como um **ícone de bola azul na bandeja** (ao lado do relógio; se estiver oculto, clique na setinha `^`).
2. Entre na chamada (Discord/TeamSpeak) e assista à transmissão de tela do host normalmente.
3. Quando o host iniciar os Reels, o dock aparece automaticamente na **direita da tela** (por cima de qualquer janela, inclusive jogo em tela cheia em modo janela sem borda):
   - **grip** (`⋮⋮` no topo): arraste para mover o dock; a posição fica salva.
   - **Skip** (`? 0/1`): vota para pular o Reel (metade dos participantes precisa votar).
   - **PRO MAX** (`PRO` / `!`): aciona a sirene + GIFs na tela do host; mostra o tempo de recarga.
   - **Pausa** (`PAUSA`): abre o painel para pedir pausa ao host. Escolha 30s / 1m / 2m / 5m. O motivo é **opcional** (o host vê o pedido e aprova ou recusa).
   - **REEL**: **clique esquerdo** abre o Reel atual no navegador padrão; **clique direito** copia o link do Reel.
4. Fora dos botões, o dock é **totalmente transparente e clique-atravessa** (dá para clicar no que estiver atrás).
5. **Bandeja:**
   - **Clique esquerdo:** mostra/oculta o dock.
   - **Clique direito:** menu **Mostrar/Ocultar dock** e **Sair**.
   - Sair fecha o app e remove o espectador do host na hora. (Não há início automático com o Windows.)

Requisitos: Windows 10/11 com **Microsoft Edge WebView2 Runtime** (já vem instalado por padrão no Windows 11 e na maioria dos Windows 10; se faltar, instale o "Evergreen Bootstrapper" da Microsoft).

## Onde ficam os dados

- `%APPDATA%\ReelsLiveOverlay\config.txt` — ID de espectador (gerado na primeira execução) e posição do dock na tela.
- `%LOCALAPPDATA%\ReelsLiveOverlay\WebView2\` — cache do WebView2.
- `%APPDATA%\ReelsLiveOverlay\error.log` — só é criado se o WebView2 falhar ao iniciar.
- O app não tem nome de usuário, sala, cadastro nem servidor próprio; usa o mesmo host PeerJS público do Reels Live.

## Personalizar o ícone

1. Salve a imagem desejada em `overlay-app/app-icon.png` (fundo preto vira transparente automaticamente; PNG, JPG ou BMP — ou use `icon-source.png` para ter prioridade).
2. Gere o `.ico` e o preview:
   ```powershell
   pwsh -NoProfile -ExecutionPolicy Bypass -File tools/build-icon.ps1
   ```
   Isso atualiza `app.ico` (16 a 256 px, PNG) e `icon-preview.png`.
3. Compile de novo (veja abaixo) e substitua o `.exe` em `dist/`.

## Compilar (para desenvolvedores)

Requisitos: [Rust](https://rustup.rs/) (toolchain MSVC `stable-x86_64-pc-windows-msvc`) + Visual Studio Build Tools (C++). O WebView2 Runtime já vem no Windows.

```powershell
cd overlay-app
pwsh -NoProfile -ExecutionPolicy Bypass -File tools/build-icon.ps1   # opcional, se trocou o ícone
cargo build --release
```

O executável sai em `target\release\ReelsLiveOverlay.exe` (~0,5 MB). Copie para `dist\ReelsLiveOverlay.exe` para publicar.

### Estrutura

- `src/main.rs` — app nativo em Rust/Win32: janela transparente `WS_EX_TOOLWINDOW | WS_EX_TOPMOST` criada escondida, ícone de bandeja, ícone, menu, região de clique (`SetWindowRgn` montada a partir dos botões visíveis), arraste pela alça, abrir link no navegador, copiar para o clipboard, instância única e WebView2 embutido.
- `web/index.html`, `web/overlay.css`, `web/overlay.js`, `web/vendor/peerjs.min.js` — UI e cliente PeerJS (espectador), embutidos no `.exe` na compilação.
- `tools/build-icon.ps1` — pipeline do ícone (`app-icon.png` → `app.ico` + `icon-preview.png`).
- `app.rc`, `app.manifest`, `build.rs` — recursos do Windows (ícone + manifest DPI PerMonitorV2).
- `dist/ReelsLiveOverlay.exe` — binário portátil publicado para download.

### Notas técnicas

- **Comunicação:** JS ↔ nativo por `window.chrome.webview.postMessage`: `show|1/0`, `region|x,y,w,h,r;...`, `dragstart`/`dragmove`/`dragend`, `open|url`, `copy|url`, `saveid|id`; nativo → JS: `trayhidden|1/0`.
- **Escala:** o dock compensa a escala de texto do Windows (`--k = escala do sistema / devicePixelRatio`) para manter o mesmo tamanho físico da extensão (botões de 44 px lógicos) e a janela é dimensionada pela DPI do sistema.
- **Instância única:** abrir o `.exe` de novo com ele já rodando não abre uma segunda cópia (a segunda execução sai em silêncio em poucos milissegundos; o app que já está na bandeja continua normal).
- **Variáveis de ambiente (só para testes locais):** `REELSLIVE_OVERLAY_HOST_ID` (troca o ID do host PeerJS) e `REELSLIVE_OVERLAY_DEBUG_PORT` (abre porta de depuração remota do WebView2 para testes automatizados).
