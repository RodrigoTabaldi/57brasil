import type { Metadata } from "next";
import Link from "next/link";

export const metadata: Metadata = { title: "Privacidade e dados pessoais" };

export default function PrivacyPage() {
  return <main id="main-content" className="container empty-page privacy-page">
    <h1>Privacidade e dados pessoais</h1>
    <p>Este aviso explica como a 57 Brasil utiliza dados pessoais nas funcionalidades disponíveis do site.</p>

    <section><h2>Dados que utilizamos</h2><p>Para criar sua conta, solicitamos nome, e-mail, celular e senha; o CPF é opcional. Usamos esses dados para identificar você, permitir o acesso, administrar seu cadastro e carrinho e recuperar sua senha quando solicitado. A senha é armazenada em formato protegido pelo sistema de autenticação.</p><p>Quando você manifesta interesse em uma peça, registramos a solicitação e a quantidade. Para solicitações de produtos, também registramos o endereço informado. Na consulta de frete, utilizamos o CEP para buscar opções de entrega.</p></section>

    <section><h2>Cookies e armazenamento</h2><p>A conta utiliza um cookie necessário para autenticação, configurado com duração de oito horas e renovação durante o uso. Você pode controlar cookies pelo navegador, mas desativá-los pode impedir o acesso à conta. A seleção de veículo pode aparecer na URL e no histórico do navegador.</p><p>Guardamos no armazenamento local do navegador sua confirmação de leitura deste aviso. Se você limpar esses dados, o aviso será exibido novamente. O código atual do site não inclui cookies de publicidade ou análise no frontend. Em ambiente de teste, uma tentativa de pedido pode ser guardada temporariamente no armazenamento local do navegador, inclusive com o endereço informado.</p></section>

    <section><h2>Compartilhamento e conservação</h2><p>Os dados podem ser acessados pela equipe responsável pelo atendimento e pela operação do site. A hospedagem, o envio de e-mails de recuperação e a consulta de frete podem envolver prestadores de serviço, conforme a configuração utilizada. Os dados são conservados enquanto necessários às finalidades informadas e, quando aplicável, ao cumprimento de obrigações legais ou ao exercício de direitos.</p><p>A identificação dos prestadores e os prazos específicos de conservação dependem de validação pela empresa.</p></section>

    <section><h2>Seus direitos</h2><p>Na <Link href="/conta">Minha conta</Link>, você pode consultar seus dados e corrigir nome, celular e CPF. A LGPD também prevê, conforme o caso, direitos como confirmação e acesso ao tratamento, correção, anonimização, bloqueio ou eliminação, portabilidade, informação sobre compartilhamento, oposição e revogação do consentimento quando essa for a base do tratamento.</p><p>O canal para as demais solicitações de privacidade ainda precisa ser definido e divulgado pela empresa.</p></section>
  </main>;
}
