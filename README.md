# 🧅 Cebolão

Ajudante para quem joga **Medivia** com vários personagens ao mesmo tempo, no Windows.

O Cebolão recorta partes da janela do jogo (vida, mana, inventário, chat...) e as mostra em janelinhas
"sempre no topo", ao vivo. Assim você acompanha todos os seus chars numa tela só. Ele também pode apertar
teclas e clicar sozinho, conforme regras que você monta (por intervalo de tempo, por cor na tela ou por
texto que aparece no jogo).

> Ele não injeta nada no jogo e não lê a memória do processo. Ele só **vê** a janela (um print, como o
> Windows faz) e **envia** teclas e cliques como mensagens de janela.

---

## ✨ O que ele faz

### 🪟 Janelas recortadas (réplicas)
- Você escolhe áreas da janela do jogo, e cada uma vira uma janelinha **ao vivo, sempre no topo**.
- As regiões valem para **todos os personagens**: é só configurar uma vez.
- Arraste para mover e puxe o canto para redimensionar (a proporção é mantida). O botão direito abre opções de tamanho e opacidade.
- **Clicar numa janelinha leva para o jogo daquele personagem.**
- **Travar posições**: arrastar move todas juntas, e Ctrl+arrastar move só um personagem.
- **Manter personagens alinhados**: mexeu em um, os outros acompanham.
- As posições ficam salvas e as janelas reabrem sozinhas ao iniciar o programa.
- Se o cliente do jogo for fechado e aberto de novo, as janelinhas se reconectam sozinhas.

### ⌨️ Teclas e cliques automáticos
Você monta regras e liga a automação por personagem. Ao criar uma regra, você escolhe o tipo, e a janela só mostra as opções daquele tipo:
- **Apertar tecla de tempo em tempo**, com um tempo sorteado entre um mínimo e um máximo.
- **Fazer runas**: você escolhe a hotkey e a runa (UH, SD, GFB, Explosive, Explosion, Magic Wall, Destroy Field). Antes da primeira runa,
  o Cebolão abre o Ctrl+K, lê o texto da hotkey e, só se estiver diferente, troca o texto, marca *Send automatically* e dá Ok.
  Depois ele lê a mana na janela *Health* do jogo (a barrinha azul) e aperta a hotkey enquanto houver mana para a runa
  (UH 80, SD 180, GFB 110, Explosive 1050, Explosion 145, Magic Wall 250, Destroy Field 60; dá para mudar). Quando a mana fica abaixo disso,
  ele para e espera a mana encher toda antes de voltar. A leitura usa o leitor de texto (OCR) que já vem no Windows 10/11.
- **Fazer food**: aperta a hotkey de fazer food (escolhida numa lista), com um tempo sorteado entre um mínimo e um máximo.
  Lê a *Capacity* na janela Health e para de apertar se ela estiver abaixo de 20 (dá para mudar), voltando quando subir.
- **Comer food**: você adiciona as imagens da comida e escolhe a área (ex.: a mochila). O Cebolão clica com o botão direito na comida até
  aparecer *"You are full."* ou a comida sumir, e depois volta a tentar num tempo sorteado.
- **Avançada**: todas as opções abaixo.

Uma regra avançada define:
- **O que fazer:** apertar uma tecla, dar clique esquerdo ou dar clique direito. Pode repetir um número sorteado de vezes.
- **Quando fazer:**
  - **sempre**, a cada intervalo;
  - quando uma **cor aparecer** num pixel ou numa área (ex.: vida baixa);
  - quando uma **cor sumir** (ex.: buff acabou).
- **Intervalo sorteado** entre um mínimo e um máximo, para não ser sempre igual.
- **Condição extra:** só executa se uma certa cor estiver numa certa área.
- **Bloqueio por imagem:** não executa se uma imagem estiver na tela (ex.: *"You are full."*) e pausa a regra por um tempo.
  Já vêm imagens prontas (comidas, *"You are full."*), e você pode adicionar as suas.
- A regra mais acima da lista tem prioridade.
- **Tecla global** (padrão: `Pause`) que liga e desliga a automação de todos os personagens de uma vez.

### 🔔 Alertas
- **Faixa piscando** quando a janela do jogo está minimizada, porque aí a imagem congela e a automação não enxerga nada.
- **Faixa azul** quando o char fica **sem blank rune** (o jogo mostra *"You need a magic item to cast this spell."*).
  No 2º aviso, o Cebolão pode **deslogar o personagem** (Ctrl+Q). Essa opção pode ser desligada.

### 🎨 Aparência
- Três temas: **Claro**, **Escuro** e **Medivia** (laranja, no estilo das janelinhas do jogo).
- Log com tudo o que foi feito: tecla enviada, regra bloqueada, char deslogado...

---

## 🛡️ Travas de segurança
- Só reconhece a janela do **cliente do Medivia** (janela SDL com "Medivia" no título). Um vídeo ou uma aba do
  navegador com "Medivia" no nome é ignorado, assim como outros jogos.
- Nunca manda tecla ou clique para outra janela que não seja a do Medivia.
- Com o jogo minimizado, as regras que dependem de cor ou imagem não disparam, porque não dá para conferir a tela.

---

## 📥 Como usar
1. Baixe o `cebolao.exe` na página de [**Releases**](../../releases). Não precisa instalar nada.
   Depois, para pegar as versões novas, é só clicar em **Atualizar** no programa.
2. Coloque o exe numa pasta própria. Ele cria ali o `config.json` (suas configurações) e a pasta `imagens`.
3. Abra o Medivia com seus personagens e depois abra o Cebolão.
4. Clique em **Editar regiões...** para escolher as áreas a recortar.
5. Se quiser automação, clique em **Configurar** e marque os personagens em que ela deve rodar.

> ⚠️ Usar automação pode ir contra as regras do servidor. Use por sua conta e risco.

---

## 🛠️ Compilar a partir do código
Requer o [.NET 10 SDK](https://dotnet.microsoft.com/download).

```powershell
cd MediviaHelper

# exe único, que roda sem precisar do .NET instalado (~50 MB)
dotnet publish -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:EnableCompressionInSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true

# exe pequeno (precisa do .NET 10 Desktop Runtime instalado)
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

O exe fica em `MediviaHelper\bin\Release\net10.0-windows10.0.19041.0\win-x64\publish\`.

Feito em C# com Windows Forms.
