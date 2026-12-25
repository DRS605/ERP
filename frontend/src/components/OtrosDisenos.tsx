import { ESTANDAR, useDisenos, type TipoImpreso } from "../lib/disenosImpresos";
import { MenuFila } from "./MenuFila";

/** Junto a «Imprimir»: los diseños de la empresa para ese documento, por si hace falta otro que el suyo. Sin diseños propios no sale. */
export function OtrosDisenos({ tipo, onElegir }: { tipo: TipoImpreso; /** El identificador del diseño, o «estandar». */ onElegir: (diseno: string) => void }) {
  const suyos = (useDisenos().disenos ?? []).filter((d) => d.tipo === tipo && d.correcto);
  if (suyos.length === 0) return null;
  return (
    <MenuFila etiqueta="Imprimir con otro diseño">
      {(cerrar) => (
        <>
          <span className="titulo-menu">Imprimir con otro diseño</span>
          {[{ id: ESTANDAR, nombre: "Estándar" }, ...suyos].map((d) => <button key={d.id} type="button" role="menuitem" onClick={() => { cerrar(); onElegir(d.id); }}>{d.nombre}</button>)}
        </>
      )}
    </MenuFila>
  );
}
