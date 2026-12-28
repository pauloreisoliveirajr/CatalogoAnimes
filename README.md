# Acervo Anime

Catálogo pessoal em ASP.NET Core 10, Blazor Interactive Server e SQLite. A aplicação indexa as pastas de mídia e mantém o último inventário disponível mesmo com HDs desligados. As varreduras leem nomes, tamanhos e datas dos arquivos.

## Instalar no Windows

1. Baixe o ZIP do catálogo para Windows x64 na página de [Releases](https://github.com/pauloreisoliveirajr/CatalogoAnimes/releases) e extraia em uma pasta própria. O pacote inclui o runtime do .NET.
2. No PowerShell, abra a pasta extraída e execute `./CatalogoAnimes.Web.exe --urls http://localhost:5182`.
3. Abra [http://localhost:5182](http://localhost:5182), entre em **Origens e varreduras**, cadastre e teste uma pasta. Salve a origem e clique em **Atualizar catálogo** para iniciar a primeira varredura.
4. Para deixar o catálogo rodando em segundo plano, configure o [Agendador de Tarefas](#inicialização-automática-no-windows).

Ao atualizar uma instalação existente, faça um [backup](#backup-e-restauração) e pare o catálogo. Extraia a nova versão em uma pasta local. Preserve a pasta `App_Data` e reaplique as configurações da instalação anterior. Se mudar a pasta da aplicação, aponte `Catalog__Database` para o banco existente e atualize o caminho do executável e o diretório **Iniciar em** da tarefa.

## Executar pelo código-fonte

Abra [CatalogoAnimes.slnx](CatalogoAnimes.slnx) no Visual Studio 2026 com a carga de trabalho **ASP.NET e desenvolvimento Web**. Selecione **CatalogoAnimes.Web** e o perfil **Catálogo local**, depois pressione **F5**. O perfil abre o catálogo em [localhost:5182](http://localhost:5182).

A solução foi compilada com o SDK **10.0.403** e com o **Visual Studio 2026 Community 18.11.3**, usando `devenv.com /Build Debug`. Os testes foram executados com `dotnet test` e o perfil local foi verificado pelo navegador. Consulte a [tabela oficial de compatibilidade](https://learn.microsoft.com/en-us/dotnet/core/porting/versioning-sdk-msbuild-vs) para outras versões.

~~~powershell
dotnet restore CatalogoAnimes.slnx
dotnet build CatalogoAnimes.slnx
dotnet test CatalogoAnimes.slnx
dotnet run --project CatalogoAnimes.Web --launch-profile "Catálogo local"
~~~

Em desenvolvimento, a primeira abertura cria um catálogo vazio em **catalogo-dev.db**. Para usar a demonstração, aponte **Catalog__Database** para um banco de teste novo e defina **Catalog__SeedDemo=true** antes de executar. A demonstração inclui dois HDs sintéticos acessíveis e um desligado. As varreduras dessas origens ignoram consultas externas automáticas.

## Piloto com seus HDs

1. Se o PC dos HDs ficar ligado, rode a aplicação nele e use caminhos absolutos como **D:\Animes**. Se o servidor do catálogo ficar em outro PC, compartilhe somente as pastas de mídia e use caminhos UNC como **\\PC-MIDIA\Animes-HD1**.
2. Use uma conta com leitura das mídias e gravação no diretório local do banco. Para tarefa agendada ou serviço Windows, teste o acesso ao UNC com a própria identidade que executará a aplicação. Letras mapeadas dependem da sessão do Windows. [Microsoft Learn](https://learn.microsoft.com/en-us/windows/win32/services/services-and-redirected-drives)
3. Em **Origens e varreduras**, use **Adicionar origem** e **Testar pasta**. Para **D:\Animes\Anime A\Temporada 01** use nível 1. Para **D:\Animes\Séries\Anime A\Temporada 01** use nível 2. Confira a amostra antes de salvar. Em Windows, a opção de diferenciar maiúsculas de minúsculas começa desativada.
4. Use **Atualizar catálogo** em uma coleção pequena. Inclua séries, filmes e arquivos com nomes fora do padrão. Em **Revisão do catálogo**, associe ao mesmo anime as pastas que pertencem à mesma obra. Se a letra do disco ou o compartilhamento mudar, edite a raiz da origem existente.
5. Compare os totais da primeira e da segunda varredura, teste com uma origem desligada e repita após reconectar. Anote a duração das varreduras e das consultas online, e confira a busca e a paginação em outro dispositivo antes de definir um intervalo de atualização.

As extensões padrão são **.mkv**, **.mp4**, **.avi** e **.webm**. Altere a lista **Inventory:Extensions** no arquivo de configuração do servidor se necessário. O botão **Copiar caminho** usa o caminho que o servidor conhece. Em outro computador, um caminho local como **D:\Animes** serve como referência, enquanto um UNC pode ser aberto por uma conta com permissão nesse compartilhamento.

### Abrir pastas de outro PC

No servidor Windows, entre como responsável pelo catálogo pelo endereço `localhost` e use **Abrir pasta** normalmente. Para abrir a pasta no Explorador de outro PC Windows, a origem precisa estar cadastrada no catálogo com um caminho de rede, como `\\PC-MIDIA\Animes-HD1`.

Baixe o ZIP do iniciador para Windows x64 na página de [Releases](https://github.com/pauloreisoliveirajr/CatalogoAnimes/releases) ou [gere os pacotes a partir do código-fonte](#gerar-os-pacotes-windows). Extraia o ZIP no PC que vai acessar o catálogo.

No PC cliente, rode o comando abaixo no PowerShell, na pasta que contém o executável. Informe todas as raízes que deseja abrir nessa conta do Windows. Uma nova instalação atualiza essa lista.

~~~powershell
.\CatalogoAnimes.FolderLauncher.exe instalar '\\PC-MIDIA\Animes-HD1'
~~~

Abra o catálogo, entre como responsável e clique em **Abrir pasta**. O navegador pode pedir confirmação para abrir o iniciador. O Explorador usa as permissões da conta atual do Windows. **Copiar caminho** fica disponível para os demais caminhos e para quem ainda não instalou o iniciador.

Em **Origens e varreduras**, o painel **Diagnóstico** mostra consultas e traduções pendentes. Cada origem informa quando o acesso foi verificado e o resultado da última varredura. A ficha indica a raiz de rede a autorizar no iniciador.

## Metadados online

O catálogo consulta a API pública do **Kitsu** automaticamente, sem conta, token ou chave. A busca usa o título limpo e compara os resultados com o ano e o tipo do anime quando conhecidos. Os gêneros são exibidos em português. [Documentação do Kitsu](https://hummingbird-me.github.io/api-docs/)

A grade do catálogo e a ficha exibem o pôster do Kitsu ou a imagem de capa quando o pôster estiver ausente. Os títulos já associados entram na fila de atualização na primeira abertura desta versão. Para atualizar um título específico, abra a revisão do anime e use **Repetir consulta**.

Para usar sua própria imagem, abra **Revisar anime → Foto do anime**, escolha um JPG, PNG ou WebP de até 8 MB e clique em **Salvar foto**. A imagem manual tem prioridade e faz parte do backup do SQLite. Use **Remover foto manual** para voltar à capa do Kitsu, quando disponível.

Em **Revisar anime → Revisão manual**, use **Marcar como revisado** para registrar a revisão e ocultar o título quando o filtro **Apenas títulos com revisão pendente** estiver ativo. As consultas ao Kitsu preservam a marcação. Para reabrir a revisão, use **Desmarcar revisão**.

Na tela **Catálogo**, combine os filtros de gênero, ano e revisão com a busca por título. O responsável pode adicionar ou remover um favorito na ficha do anime. A opção **Só favoritos** mostra a lista compartilhada do acervo. Na ficha, o resumo por temporada conta episódios únicos com numeração reconhecida e aponta possíveis lacunas entre o primeiro e o último episódio identificado.

As sinopses públicas do Kitsu entram na fila de tradução para **português do Brasil** assim que são capturadas. A fila também inclui as sinopses já salvas. O catálogo envia trechos da sinopse pública ao **MyMemory**, que funciona sem chave e limita o uso anônimo a 5.000 caracteres por dia. A ficha mostra o original enquanto a tradução estiver pendente. A fila salva o progresso e retoma a tradução quando o serviço volta a aceitar consultas. A descrição manual, editada em **Revisão do catálogo**, tem prioridade. [Limites do MyMemory](https://mymemory.translated.net/doc/usagelimits.php)

Quando o MyMemory pede uma pausa, a ficha indica o horário da próxima tentativa. Para solicitar a cota de 50.000 caracteres diários oferecida pelo MyMemory, preencha opcionalmente **Metadata:MyMemoryContactEmail** com um e-mail válido em `appsettings.json` ou use a variável **Metadata__MyMemoryContactEmail** no servidor. O endereço é enviado ao MyMemory junto às consultas como contato. [Parâmetro de contato do MyMemory](https://mymemory.translated.net/doc/spec.php)

Na primeira inicialização após a troca de provedor, a migração do SQLite descarta os metadados e candidatos do TMDB e enfileira os títulos do acervo para consulta no Kitsu. Títulos editados, descrições manuais e associações de pastas são preservados. As novas consultas ocorrem em segundo plano. Em **Revisão do catálogo**, você pode escolher entre os resultados sugeridos ou repetir a consulta.

O cache de sinopses, gêneros, anos e candidatos expira por padrão em 150 dias. Para ajustar esse período, use **Metadata:CacheDays**. Quando a API está indisponível, a fila tenta novamente e o catálogo permanece consultável.

## Hospedar na rede local

Publique o binário para uma pasta local do servidor e configure uma única instância da aplicação. Sem configuração adicional, o catálogo aceita conexões locais. Para acesso de outros dispositivos, escolha uma das opções:

- **Rede de confiança com consulta livre.** Configure **Catalog__AllowAnonymousLan=true** e **ASPNETCORE_URLS=http://0.0.0.0:5182**. Acesse pelo IP do servidor. As páginas de configuração e revisão ficam disponíveis apenas pela interface local do servidor.
- **Rede compartilhada.** Configure **Catalog__OwnerName** e **Catalog__OwnerPassword** na conta que hospeda o processo. O catálogo exige login e essa conta configura as origens. Sirva por HTTPS com certificado confiável pelos dispositivos, usando um endpoint Kestrel com HTTPS. Guarde o certificado e a senha nas configurações privadas do servidor.

Restrinja a porta de entrada no firewall à rede local. Configure **Catalog__Database** com um caminho absoluto em disco local, como **E:\Dados\CatalogoAnimes\catalogo.db**. Confirme que a conta que hospeda a aplicação consegue gravar no diretório do SQLite e das chaves locais de sessão.

### Inicialização automática no Windows

1. Abra o **Agendador de Tarefas** e escolha **Criar tarefa**. Use uma conta com acesso às origens e selecione **Executar somente quando o usuário estiver conectado**. Essa sessão interativa permite usar **Abrir pasta** no Explorador do servidor.
2. Em **Disparadores**, crie um disparador **Ao fazer logon** para essa conta.
3. Em **Ações**, selecione **Iniciar um programa** e use `powershell.exe`. Em **Iniciar em**, informe a pasta da publicação. Em **Adicionar argumentos**, use a linha abaixo, ajustando o caminho do executável e a configuração de rede se necessário.

~~~text
-NoProfile -NonInteractive -WindowStyle Hidden -Command "& 'C:\AcervoAnime\CatalogoAnimes.Web.exe' '--urls' 'http://localhost:5182'; exit $LASTEXITCODE"
~~~

4. Em **Configurações**, habilite a execução sob demanda, remova o limite de duração e selecione **Não iniciar uma nova instância**. Salve, encerre qualquer execução manual do catálogo e execute a tarefa. Teste pelo navegador e novamente após fazer logon.

Para hospedar o catálogo sem uma sessão aberta, configure a tarefa para execução em segundo plano com uma conta que acesse as origens. Nessa configuração, a abertura pelo Explorador no servidor depende de uma sessão interativa.

### Gerar os pacotes Windows

Com o SDK do .NET 10 instalado, rode este comando no PowerShell 7 na raiz da solução. Os pacotes ficam em `artifacts`.

~~~powershell
./scripts/Publish-Windows.ps1 -Version '1.0.0'
~~~

## Backup e restauração

A operação **backup** usa a API de cópia do SQLite, inclusive com a aplicação gravando em WAL, e verifica a integridade da cópia. O diretório de destino deve existir. Forneça um novo nome a cada execução.

~~~powershell
.\CatalogoAnimes.Web.exe backup "E:\Dados\CatalogoAnimes\catalogo.db" "E:\Backups\catalogo-2026-11-24.db"
~~~

Para verificar uma restauração, use a cópia em um caminho novo, aponte **Catalog__Database** para esse caminho e abra uma instância de teste em uma porta diferente. Confira origens, títulos editados, associações de pastas, descrições manuais e fila de metadados. Para restaurar no servidor, encerre a aplicação e aponte **Catalog__Database** para o arquivo restaurado. Mantenha o banco anterior até confirmar o funcionamento da restauração. Aplique às cópias que contêm metadados a mesma política de retenção usada no banco.

## Licença

O código do Acervo Anime é distribuído sob a [licença MIT](LICENSE).
