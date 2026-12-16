# Spec: Gestão de contas de clientes

## Contexto

O time de Onboarding do banco KRT precisa de uma API para gerenciar as contas dos clientes. Outras áreas, como Prevenção a Fraude e Cartões, dependem de saber o que acontece com essas contas.

## Dados da conta

| Campo | Regra |
|---|---|
| ID | GUID gerado pelo sistema, nunca muda |
| Nome do titular | Obrigatório, com pelo menos um nome e um sobrenome |
| CPF | Obrigatório, válido e não pode ser alterado |
| Status | Ativa ou Inativa |

## Histórias e critérios de aceite

### 1. Criar conta

- Com nome e CPF válidos, a conta é criada com status Ativa.
- Sem nome, sem sobrenome ou com CPF inválido, a criação é recusada e o motivo é informado.
- Se já existir conta não excluída com o mesmo CPF, a criação é recusada.
- Se a única conta com aquele CPF tiver sido excluída, uma nova conta pode ser criada.

### 2. Consultar conta

- Com um ID existente, retorna os dados da conta.
- Com um ID inexistente, informa que a conta não foi encontrada.

### 3. Atualizar conta

- É possível alterar o nome do titular, o status ou ambos. O que não for enviado permanece como está.
- Com nome sem sobrenome, status inválido ou nenhum campo enviado, a alteração é recusada.
- Se os valores enviados forem iguais aos atuais, a alteração é aceita e retorna a conta como está, sem registrar alteração nem gerar aviso.
- Com um ID inexistente, informa que a conta não foi encontrada.

### 4. Deletar conta

- A exclusão é lógica: o registro permanece no banco com a data da exclusão e com o status Inativa.
- Para quem usa a API, a conta deixa de existir: não pode mais ser consultada, alterada nem excluída de novo.
- Com um ID inexistente, informa que a conta não foi encontrada.

### 5. Avisar as outras áreas

- Toda conta criada, atualizada ou deletada gera um aviso.
- Cada área recebe o aviso de forma independente: a falha de uma não afeta as outras.
- Uma nova área pode passar a receber avisos sem mudança nesta API.
- Se o serviço de avisos estiver fora do ar, o aviso é enviado quando ele voltar.
- Uma operação recusada não gera aviso, nem uma alteração que não muda nada.

### 6. Evitar consultas repetidas ao banco

- A primeira consulta de uma conta no dia busca no banco de dados. As seguintes, no mesmo dia, não buscam.
- O dia termina à meia-noite, no horário de Brasília.
- Depois de uma alteração ou exclusão, o dado antigo deixa de ser usado.
- Se o armazenamento temporário estiver fora do ar, a consulta continua funcionando pelo banco.

### 7. Falhas

- Se o banco de dados estiver fora do ar, quem chamou é informado de que o serviço está temporariamente indisponível.
- Se ocorrer um erro não previsto, quem chamou recebe uma mensagem genérica, e o detalhe fica só no log.

## Decisões sobre o que o enunciado deixa em aberto

| Tema | Decisão | Motivo |
|---|---|---|
| Contas por CPF | Uma não excluída | Evita cadastro duplicado no onboarding |
| Exclusão | Lógica | Mantém a rastreabilidade, importante em um banco |
| Inativa x excluída | São diferentes | A inativa continua visível e pode ser reativada. A excluída não |
| Status inicial | Ativa | O enunciado não prevê etapa de aprovação |
| Alteração de CPF | Não permitida | O CPF identifica o titular |
| CPF nas respostas | Mascarado, como `***.456.789-**` | Reduz a exposição de dado pessoal |
| Status na exclusão | Passa para Inativa | A conta excluída não fica registrada como Ativa |
| Alteração sem mudança | Aceita, sem aviso | O aviso representa algo que de fato mudou |

## Fora do escopo

- Login e controle de acesso
- Saldo, transações e cartões
- Listagem de todas as contas
- Os sistemas das outras áreas
