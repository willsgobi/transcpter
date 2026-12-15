# Roadmap incremental

Cada fase deve produzir uma versão utilizável e passar pelos critérios de
aceite antes da próxima. A entrega atual implementa a Fase 2, sem iniciar a Fase 3.

## Fase 1 — Fundação e gravação local

Entregas:

- AGENTS.md, arquitetura, roadmap e fontes de dependências verificadas.
- Solução .NET 10 com Domain, Application, Infrastructure, Desktop e testes.
- DI por construtor, MVVM, comandos assíncronos e interface WPF acessível por teclado.
- Descoberta de endpoints ativos de captura e renderização.
- Capturas WASAPI independentes, WAVs separados e manifesto de sessão.
- Iniciar, pausar com liberação dos dispositivos, retomar em novo segmento e parar.
- Tratamento de falhas, filas limitadas e encerramento seguro da janela.
- Testes automatizados sem gravação e roteiro de hardware com início explícito.

Aceite:

- Build Release completo sem avisos; testes e formatação aprovados.
- Restore com locks válidos, auditoria transitiva e licenças revisadas.
- Abrir/atualizar/errar nunca inicia uma gravação.
- Microfone e sistema resultam em WAVs distintos e reproduzíveis.
- Pausa não captura; retomada mantém a mesma sessão sem sobrescrever arquivos.
- Falha em uma origem interrompe ambas e preserva arquivos parciais.
- Execução sem rede e sem administrador validada em máquina Windows real.
- Testes manuais de silêncio, desconexão e fechamento concluídos.

Situação desta entrega: código inicial escrito; critérios bloqueados ou não
executados ficam explicitamente registrados em [validation.md](validation.md).

## Fase 2 — Biblioteca local de sessões

Adicionar SQLite e Entity Framework Core somente aqui. Definir o domínio de
metadados, migrações, listagem/abertura/exclusão explícita de sessões, retenção e
detecção de sessões incompletas. Planejar importação dos manifestos da Fase 1.

Aceite: migrações reversíveis ou com backup definido; testes com SQLite real
temporário; dados antigos preservados; exclusão explícita e recuperação sem
reiniciar captura. Sem inferência nesta fase.

Implementação: catálogo EF Core/SQLite, importação de manifestos, abertura de
metadados, detecção de incompletude, lixeira/restauração e exclusão confirmada.
A retenção é manual, sem expiração. Restore bloqueado, build Release, 39 testes,
formatação e auditoria transitiva foram aprovados pelo agente, incluindo SQLite
real e a versão nativa corrigida. A homologação visual e de hardware permanece
pendente; os resultados constam em [validation.md](validation.md).

## Fase 3 — Transcrição offline com Whisper.net

Adicionar Whisper.net e runtime nativo verificados. Importar modelos locais com
hash conferido em ação separada da gravação. Criar processamento cancelável,
normalização de áudio derivado e timestamps por origem/segmento. Preservar WAVs
originais. Começar com transcrição após encerrar a gravação.

Aceite: modelo ausente gera instrução clara, sem download automático; execução
sem rede; testes com fixtures sintéticas; limites de memória e duração medidos;
cancelamento mantém a sessão íntegra. Qualidade medida em corpus autorizado.

## Fase 4 — Diarização local

Avaliar Pyannote Audio em processo local isolado, compatibilidade Python,
licenças e distribuição offline dos modelos. Mapear locutores à linha temporal
sem confundir canal de captura com identidade. Não implementar integração vazia
ou instalar o runtime antes dessa decisão.

Aceite: alinhamento temporal medido, execução offline reproduzível, resultados
editáveis, falhas isoladas e testes com áudio consentido. Eventuais credenciais
de provisionamento ficam no Credential Manager/DPAPI, fora dos arquivos locais.

## Fase 5 — Documentos estruturados com inferência local

Avaliar Ollama para entrevistas, reuniões e cursos, com templates e revisão pelo
usuário. Serviço local e modelos já provisionados; sem fallback para serviços
externos. A integração precisa restringir destinos a loopback e impedir acesso
externo durante gravação/transcrição. A geração começa somente por ação explícita.

Aceite: entradas e saídas locais, cancelamento, limites de contexto, indicação de
conteúdo gerado e referências aos trechos transcritos; nenhum modelo baixa
automaticamente. Testar prompts como dados não confiáveis.

## Fase 6 — Exportação e distribuição

Adicionar Open XML SDK para DOCX e QuestPDF para PDF, após verificar versões e
licenças, inclusive requisitos da licença QuestPDF. Exportar somente destinos
selecionados pelo usuário. Consolidar instalação por usuário, assinatura,
acessibilidade, diagnóstico local opt-in e documentação operacional.

Aceite: documentos abrem em leitores independentes, metadados revisados, ausência
de links/requisições externos, instalação sem administrador e regressão completa
offline. Não adicionar analytics ou upload em nenhuma fase.
