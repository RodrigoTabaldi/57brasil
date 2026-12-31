import Link from "next/link";
import Image from "next/image";
import { CarFront, ShoppingBag } from "lucide-react";
import { AccountMenu } from "@/components/layout/AccountMenu";
import { SearchBox } from "@/components/ui/SearchBox";
import { DepartmentMenu } from "@/components/layout/DepartmentMenu";
import { getPartTypeGroups, type PartTypeGroup } from "@/lib/catalog";

export async function SiteHeader() {
  let groups: PartTypeGroup[] = [];
  try {
    groups = await getPartTypeGroups();
  } catch { /* Keep the main catalog navigation available while the API recovers. */ }
  return <>
    <div className="topbar"><div className="shell topbar-inner"><span>57 Brasil Autopeças</span><span>Explore os itens cadastrados no catálogo</span></div></div>
    <header className="site-header">
      <div className="shell header-main">
        <Link className="brand" href="/" aria-label="57 Brasil, página inicial"><Image src="/logo-57brasil-4k.png" alt="57 Brasil" width={3840} height={1312} sizes="(max-width: 760px) 140px, 180px" priority className="brand-logo" /></Link>
        <SearchBox />
        <div className="header-actions"><AccountMenu/><Link href="/veiculo" className="header-action" aria-label="Buscar por veículo"><CarFront size={22} aria-hidden="true"/><span>Meu veículo</span></Link><Link href="/carrinho" className="header-action" aria-label="Abrir carrinho"><ShoppingBag size={22} aria-hidden="true"/><span>Carrinho</span></Link></div>
      </div>
      <div className="header-nav"><nav className="shell nav-links" aria-label="Catálogo"><Link href="/produtos">Catálogo de peças</Link><Link href="/veiculo">Buscar por veículo</Link>{groups.length > 0 && <DepartmentMenu departments={[]} demoGroups={groups} />}</nav></div>
    </header>
  </>;
}
