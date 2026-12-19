# Reels Live App

Sistema sem **nome**, sem **sala**, sem **usuários** e sem servidor pago:
- **Host:** extensão `extension-host/` (carregada no PC do host).
- **Espectadores:** extensão `extension-viewer/` (carregada no PC de cada espectador), o app web no GitHub Pages **ou** o app de overlay para PC `overlay-app/` (ícone na bandeja, para quem assiste por Discord/TeamSpeak).
- **GitHub Pages:** hospeda o app web do espectador e os dados (GIFs em `docs/assets/`).

## 1. Extensão do HOST (`extension-host/`)
Instale **apenas no PC do host**:
1. Abra `brave://extensions` ou `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação** → selecione a pasta `extension-host/`.
4. Clique no ícone da extensão e aperte **`▶ Começar Reels`**:
   - Os botões pequenos e translúcidos aparecem **como overlay na direita da tela** dos espectadores (extensão ou app web) e **também na tela do host**.
   - O host tem os **mesmos botões** dos espectadores: **Skip**, **PRO MAX**, **Pausa** e link do **Reel**.
   - Ao clicar em **`■ Encerrar Reels`**, os botões somem imediatamente.
   - **Detecção automática da aba:** identifica a aba do Instagram com o Reel pelo link, sem precisar apertar F5. Abas que já estavam abertas quando a extensão foi carregada/recarregada recebem o script automaticamente.
   - **Skip:** pula o Reel quando **metade de quem está assistindo** vota. O host conta como **1 participante igual aos espectadores** (o voto de Skip dele vale tanto quanto o de qualquer outro).
   - **PRO MAX:** toca o alarme **Nuclear Alarm Siren** (`https://www.youtube.com/watch?v=T2qwIWIrztQ`, áudio embutido em `extension-host/assets/promax-alarm.m4a`) e exibe os GIFs `GEM ALARM` e `GEM ALERT` na tela do host (os GIFs vão embutidos na extensão e são entregues como `data:` URL, então funcionam no Instagram sem bloqueio de CSP).
   - **Solicitar pausa:** os pedidos com **razão** e **tempo** chegam **somente ao host**; ao aprovar (ou pausar pelo botão), abre uma **nova aba no YouTube** com `"Let's Twist Again"` — Chubby Checker (`q1X43lcU7Ck`, com som) e mostra a imagem do Paint **`PAUSA NOS REELS!!!`** fixa no **lado direito** da tela. Ao encerrar a pausa (ou acabar o tempo), a aba do YouTube é fechada.
   - Depois de atualizar os arquivos da extensão, clique em **Recarregar** em `brave://extensions` (não precisa dar F5 nas abas abertas).

## 2. Extensão do ESPECTADOR (`extension-viewer/`)
Instale no PC de cada espectador:
1. Abra `brave://extensions` ou `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação** → selecione a pasta `extension-viewer/`.
4. Quando o host clicar em **Começar Reels**, os botões translúcidos (**Skip**, **PRO MAX**, **Pausa**, **Reel**) aparecem **automaticamente como overlay na direita de qualquer aba** (Instagram, navegador etc.), sem precisar abrir o app web nem dar F5 — inclusive em abas que já estavam abertas quando a extensão foi carregada/recarregada.
5. Ao clicar em **Encerrar Reels** no host, os botões somem sozinhos.

## 3. App Web do Espectador (`docs/`)
- **Link:** https://luccadmb.github.io/reels-live-app/
- Alternativa sem instalar extensão: mostra apenas *"Aguardando o host…"* até o host clicar em **Começar Reels**, quando os botões translúcidos aparecem no lado direito da tela.
- Sem nome, sem sala, sem cadastro de usuário.
- Os arquivos ficam em `docs/` e são publicados automaticamente no GitHub Pages pelo workflow `.github/workflows/deploy-pages.yml`.

## 4. App de overlay para PC (`overlay-app/`) — opcional
Para espectadores que assistem pelo **Discord/TeamSpeak** (ou qualquer chamada de tela), sem instalar extensão:
- **Download portátil:** [`overlay-app/dist/ReelsLiveOverlay.exe`](overlay-app/dist/ReelsLiveOverlay.exe) (~0,5 MB, não precisa instalar).
- É um app nativo leve em **Rust + Win32 + WebView2**, **só espectador** (não transmite nada), com **ícone de bola azul na bandeja** do Windows.
- **Começa escondido:** o dock com os botões **Skip**, **PRO MAX**, **Pausa** e **REEL** aparece sozinho na **direita da tela** quando o host inicia os Reels (por cima de qualquer janela) e some quando o host encerra.
- Arraste pelo grip para mover (posição salva); fora dos botões o dock é transparente e clique-atravessa.
- **REEL:** clique esquerdo abre o link no navegador padrão; clique direito **copia o link**.
- **Pausa:** escolha 30s / 1m / 2m / 5m; o **motivo é opcional**. O pedido chega ao host como `app (Overlay/Windows)`.
- **Bandeja:** clique esquerdo mostra/oculta o dock; clique direito abre **Mostrar/Ocultar dock** e **Sair**.
- Detalhes, como trocar o ícone (`overlay-app/app-icon.png`) e compilar: [`overlay-app/README.md`](overlay-app/README.md).
