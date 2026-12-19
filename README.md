# Reels Live App

Sistema sem **nome**, sem **sala**, sem **usuários** e sem servidor pago:
- **Host:** apenas a extensão `extension-host/` (carregada no PC do host).
- **Espectadores:** apenas o app web no GitHub Pages.
- **GitHub Pages:** hospeda o app do espectador e os dados (GIFs em `docs/assets/`).

## 1. Extensão do HOST (`extension-host/`)
Instale **apenas no PC do host**:
1. Abra `brave://extensions` ou `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação** → selecione a pasta `extension-host/`.
4. Clique no ícone da extensão e aperte **`▶ Começar Reels`**:
   - Os botões pequenos e translúcidos aparecem **na direita da tela** dos espectadores (app web) e **também na tela do host**.
   - O host tem os **mesmos botões** dos espectadores: **Skip**, **PRO MAX**, **Pausa** e link do **Reel**.
   - Ao clicar em **`■ Encerrar Reels`**, os botões somem imediatamente.
   - **Detecção automática da aba:** identifica a aba do Instagram com o Reel pelo link, sem precisar apertar F5. Abas que já estavam abertas quando a extensão foi carregada/recarregada recebem o script automaticamente.
   - **Skip:** pula o Reel quando **metade de quem está assistindo** vota. O host conta como **1 participante igual aos espectadores** (o voto de Skip dele vale tanto quanto o de qualquer outro).
   - **PRO MAX:** toca a **sirene atômica** e exibe os GIFs `GEM ALARM` e `GEM ALERT` na tela do host (os GIFs vão embutidos na extensão e são entregues como `data:` URL, então funcionam no Instagram sem bloqueio de CSP).
   - **Solicitar pausa:** os pedidos com **razão** e **tempo** chegam **somente ao host**; ao aprovar, abre a tela dividida **`PAUSA NOS REELS!!!`** + `"Let's twist again"` (`q1X43lcU7Ck`).
   - Depois de atualizar os arquivos da extensão, clique em **Recarregar** em `brave://extensions` (não precisa dar F5 nas abas abertas).

## 2. App Web do Espectador (`docs/`)
- **Link:** https://luccadmb.github.io/reels-live-app/
- Sem nome, sem sala, sem cadastro de usuário: mostra apenas *"Aguardando o host…"* até o host clicar em **Começar Reels**, quando os botões translúcidos aparecem no lado direito da tela.
- Os arquivos ficam em `docs/` e são publicados automaticamente no GitHub Pages pelo workflow `.github/workflows/deploy-pages.yml`.
