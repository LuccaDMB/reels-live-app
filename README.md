# Reels Live App

Sistema sem **nome**, sem **sala**, sem **usuários** e sem servidor pago:
- **Host:** extensão `extension-host/` (carregada no PC do host).
- **Espectadores:** extensão `extension-viewer/` (carregada no PC de cada espectador) **ou** o app web no GitHub Pages.
- **GitHub Pages:** hospeda o app web do espectador, os dados (GIFs em `docs/assets/`) e o `.zip` da extensão para download.

## Conexão (funciona fora da rede local)

As versões antigas usavam **WebRTC/PeerJS** (P2P). Isso só funcionava na mesma rede Wi-Fi: os servidores TURN gratuitos do PeerJS pararam de responder e, sem TURN, conexões entre NATs diferentes (redes diferentes, CGNAT, 4G/5G, firewall) não completam o handshake.

Agora a comunicação usa um **relay público HTTPS/WSS na porta 443** (ntfy.sh), sem conta e sem servidor próprio:
- **Extensão do host ↔ extensão do espectador:** tudo pelo `ntfy.sh` (HTTPS/WSS), que atravessa NAT, CGNAT, redes móveis e firewalls corporativos.
- **App web (navegador):** o `ntfy.sh` bloqueia POSTs feitos por outras origens do navegador, então o app web envia as ações (voto de skip, PRO MAX, pausa) pelos espelhos públicos `ntfy.adminforge.de` e `ntfy.mzte.de`; o host escuta em todos os servidores. O estado da live chega ao app web pelo `ntfy.sh` (WSS) e pelos espelhos.
- Latência típica de ~0,3–1s. Limite do ntfy.sh gratuito: ~250 mensagens/dia por IP (o código já agrupa/heartbeat para gastar pouco).
- As mensagens são JSON sem dados pessoais; o app não tem login, nome ou sala.

## 1. Extensão do HOST (`extension-host/`)

Instale **apenas no PC do host**:
1. Abra `brave://extensions`, `chrome://extensions`, `edge://extensions` ou `opera://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação** → selecione a pasta `extension-host/` (ou baixe `docs/downloads/reels-live-host-opera.zip`, extraia e selecione a pasta extraída).
4. Clique no ícone da extensão e aperte **`▶ Começar Reels`**:
   - Os botões pequenos e translúcidos aparecem **como overlay na direita da tela** dos espectadores (extensão) e **também na tela do host**.
   - O host tem os **mesmos botões** dos espectadores: **Skip**, **PRO MAX**, **Pausa** e link do **Reel**.
   - Ao clicar em **Encerrar Reels**, os botões somem imediatamente.
   - **Detecção automática da aba:** identifica a aba do Instagram com o Reel pelo link, sem precisar apertar F5. Abas que já estavam abertas quando a extensão foi carregada/recarregada recebem o script automaticamente.
   - **Skip:** pula o Reel quando a **maioria dos participantes** vota. O host conta como **1 participante igual aos espectadores**. Ex.: 5 assistindo → 3 votos; 7 assistindo → 4 votos; 2 participantes (host + 1 espectador) → 2 votos (não dá para 1 espectador pular sozinho). Fórmula: `floor(total / 2) + 1`.
   - **PRO MAX:** toca o alarme **Nuclear Alarm Siren** (`https://www.youtube.com/watch?v=T2qwIWIrztQ`, áudio embutido em `extension-host/assets/promax-alarm.m4a`) e exibe os GIFs `GEM ALARM` e `GEM ALERT` na tela do host (os GIFs vão embutidos na extensão e são entregues como `data:` URL, então funcionam no Instagram sem bloqueio de CSP).
   - **Solicitar pausa:** os pedidos chegam **somente ao host** com **tempo** e **motivo opcional** (pode enviar sem escrever nada). Ao aprovar (ou pausar pelo botão), abre uma **nova aba no YouTube** com `"Let's Twist Again"` - Chubby Checker (`q1X43lcU7Ck`, com som) e mostra a imagem do Paint **`PAUSA NOS REELS!!!`** fixa no **lado direito** da tela. Ao encerrar a pausa (ou acabar o tempo), a aba do YouTube é fechada.
   - Depois de atualizar os arquivos da extensão, clique em **Recarregar** na página de extensões (não precisa dar F5 nas abas abertas).

## 2. Extensão do ESPECTADOR (`extension-viewer/`) — Chrome, Edge, Brave e Opera

A mesma extensão (Manifest V3 / Chromium) funciona no **Chrome, Edge, Brave e Opera (incluindo Opera GX)**.

Instale no PC de cada espectador:
1. Abra a página de extensões do seu navegador:
   - Chrome/Brave: `chrome://extensions` / `brave://extensions`
   - Edge: `edge://extensions`
   - **Opera:** `opera://extensions`
2. Ative **Modo do desenvolvedor** (no Opera, o botão fica no canto da página de extensões).
3. Clique em **Carregar sem compactação** → selecione a pasta `extension-viewer/`.
   - Alternativa: baixe `docs/downloads/reels-live-espectador-opera.zip` (também linkado no app web e no popup), extraia o `.zip` e selecione a pasta extraída.
4. Quando o host clicar em **Começar Reels**, os botões translúcidos (**Skip**, **PRO MAX**, **Pausa**, **Reel**) aparecem **automaticamente como overlay na direita de qualquer aba** (Instagram, navegador etc.), sem precisar abrir o app web nem dar F5 — inclusive em abas que já estavam abertas quando a extensão foi carregada/recarregada.
5. Ao clicar em **Encerrar Reels** no host, os botões somem sozinhos.

Se o widget não aparecer: confira no popup da extensão se está "Host em live! Botões ativos."; se não estiver, recarregue a extensão e confira se o host está com a extensão do host em **Começar Reels** e com internet.

## 3. App Web do Espectador (`docs/`)

- **Link:** https://luccadmb.github.io/reels-live-app/
- Alternativa sem instalar extensão: mostra *"Aguardando o host."* e, quando o host clica em **Começar Reels**, exibe **botões grandes e centralizados** na página (não é mais o dock pequeno na direita): **Skipar Reel** (com contagem de votos), **PRO MAX**, **Pedir Pausa** (motivo opcional) e **Abrir Reel**.
- Sem nome, sem sala, sem cadastro de usuário.
- Os arquivos ficam em `docs/` e são publicados automaticamente no GitHub Pages pelo workflow `.github/workflows/deploy-pages.yml`.

## Solução de problemas

- **Botões não aparecem fora da rede:** atualize as duas extensões (host e espectador) para as versões novas (host 2.5.0+, espectador 2.2.0+) e recarregue ambas. Versões antigas (PeerJS) não conectam fora da mesma rede.
- **App web não reage aos cliques:** recarregue a página (Ctrl+F5) para pegar o `relay.js` novo.
- **PRO MAX sem som no host:** o áudio toca na aba de offscreen da extensão do host; se o navegador bloquear autoplay, interaja uma vez com a página do Instagram ou aumente o volume do sistema.
