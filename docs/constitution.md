# Constitution: API de Contas KRT

Regras que valem para todo o projeto. Se a spec, o plano ou o código entrar em conflito com este arquivo, este arquivo prevalece.

## 1. Arquitetura

- O projeto usa .NET 8 e se divide em Domain, Application, Infrastructure e Api.
- O Domain não depende de nenhum outro projeto nem de bibliotecas de banco, cache ou mensageria.
- A Application depende só do Domain. Ela define interfaces, e a Infrastructure as implementa.
- A Api usa controllers MVC. Controllers não têm regra de negócio.

## 2. Domínio

- As regras da conta ficam na entidade `Account` e nos value objects `Cpf` e `FullName`.
- Um objeto inválido nunca chega a existir: a validação acontece na criação.
- O estado da conta só muda por métodos da própria entidade.

## 3. Código

- Cada classe tem uma responsabilidade.
- Todo o código é escrito em inglês: classes, métodos, rotas, tabelas, eventos, mensagens de erro e testes. A exceção é `Cpf`, que não tem tradução.
- Classes, métodos, propriedades, tabelas e colunas usam UpperCamelCase, como `Account` e `HolderName`.
- Parâmetros, variáveis locais e campos do JSON usam camelCase, o padrão do .NET.
- Entre duas soluções que atendem à spec, vale a mais simples.
- Um padrão ou biblioteca só entra se resolver um problema descrito na spec.

## 4. Testes

- Toda regra de negócio tem teste unitário.
- Testes unitários não acessam banco, Redis, RabbitMQ nem rede.
- Nenhuma etapa termina com `dotnet test` falhando.

## 5. Dados e segurança

- O CPF completo não aparece em logs, eventos nem chaves de cache.
- Nenhuma conta é apagada do banco: a exclusão é sempre lógica.
- Respostas de erro não expõem detalhes internos, como stack trace ou SQL.
- Senhas e chaves não vão para o Git.
- Exemplos e testes usam só dados fictícios.

## 6. Entrega

- Cada commit é pequeno e deixa o projeto compilando.
- O README explica como rodar e o motivo das principais decisões.
- Todo código entregue é entendido e pode ser explicado por quem o entregou.
