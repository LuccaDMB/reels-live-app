# Reels Live App

Sistema sem **nome**, sem **sala da live** e sem servidor pago — tudo funciona direto por **duas extensões separadas** + o **App Web do Espectador** no GitHub Pages!

## 1. Extensão do HOST (`extension-host/`)
Instale **apenas no seu PC**:
1. Abra `brave://extensions` ou `chrome://extensions`.
2. Ative **Modo do desenvolvedor**.
3. Clique em **Carregar sem compactação** → selecione a pasta `extension-host/`.
4. Clique no ícone da extensão e aperte **`▶ Começar Reels`**:
   - Os botões pequenos e translúcidos aparecem **na direita da tela** de todos que têm a extensão ou o app web aberto!
   - Quando você clicar em **`■ Encerrar Reels`**, os botões somem imediatamente.
   - Detecta automaticamente o link do **Instagram Reels** aberto e pula sozinho quando metade dos espectadores votar **Skip**.
   - Recebe **Pedidos de Pausa** com justificativa e tempo **somente para você**; ao aprovar, abre a tela dividida **`PAUSA NOS REELS!!!`** + `"Let's twist again"` (`q1X43lcU7Ck`) fiel ao print.
   - **PRO MAX**: toca a **sirene atômica** e exibe os GIFs `GEM ALARM` e `GEM ALERT` na sua tela.

## 2. Extensão do ESPECTADOR (`extension-viewer/`)
Envie a pasta `extension-viewer/` para quem está assistindo no PC:
1. Abra `brave://extensions` ou `chrome://extensions` → **Modo do desenvolvedor** → **Carregar sem compactação** → `extension-viewer/`.
2. **Zero configuração:** não pede nome nem sala.
3. Os botões translúcidos pequenos (`Skip`, `PRO MAX`, `Pausa` e link do `Reel`) ficam **invisíveis** e só aparecem no lado direito quando o host estiver com **Começar Reels** ativo!

## 3. App Web do Espectador (celular ou PC sem extensão)
- **Link:** https://luccadmb.github.io/reels-live-app/
- Mesma regra: sem nome, sem sala — mostra apenas *"Aguardando o host…"* até você clicar em **Começar Reels**, quando os botões translúcidos aparecem no lado direito da tela.

## 4. Overlay opcional (OBS Browser Source)
- **Link:** https://luccadmb.github.io/reels-live-app/overlay.html?obs=1
- Conecta silenciosamente à extensão do host (não conta como espectador).

---

*A pasta também mantém a versão local opcional em `.NET 10` (`Program.cs` + `wwwroot/` + `iniciar.bat`) caso você queira usar o launcher nativo do MS Paint + navegador no Windows.*
