import { useEffect, useState } from "react";
import { margen } from "../lib/articulos";
import { api } from "../lib/cliente";
import { precioConMargen } from "../lib/familias";
import { eur, eurPrecio, fecha, tantoPorCiento } from "../lib/format";
import { CLASES_COSTE, conElDeLaFicha, type CosteArticulo, type CostesDeArticulo } from "../lib/margenes";
import { cantidadCon } from "../lib/unidades";

interface Props {
  productoId: string;
  unidad: string;
  /** El precio de venta y el de compra que hay escritos en la ficha. */
  venta: number | null;
  coste: number;
  costeDeComponentes: boolean;
  /** El margen que se quiere en su familia. */
  objetivo: number | null;
  /** Pone el precio de venta. Sin ella, no se puede cambiar. */
  onVender?: (precio: number) => void;
}

/** Lo que cuesta el artículo se mire como se mire, lo que deja con su precio y a cuánto habría que venderlo. */
export function CostesArticulo({ productoId, unidad, venta, coste, costeDeComponentes, objetivo, onVender }: Props) {
  const [datos, setDatos] = useState<CostesDeArticulo | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vivo = true;
    api.get<CostesDeArticulo>(`/productos/${productoId}/costes`)
      .then((r) => { if (vivo) setDatos(r && Array.isArray(r.costes) ? r : { metodo: "", existencias: 0, valor: 0, costes: [] }); })
      .catch((e: Error) => { if (vivo) setError(e.message || "No se pudieron leer sus costes."); });
    return () => {
      vivo = false;
    };
  }, [productoId]);

  if (error) return <p className="ayuda-error" role="alert">{error}</p>;
  if (!datos) return <p className="vacio-ficha">Cargando…</p>;
  const costes = conElDeLaFicha(datos.costes, coste, costeDeComponentes);
  if (costes.length === 0) return <p className="vacio-ficha">No se sabe lo que cuesta: pon su precio de compra.</p>;
  return (
    <>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Lo que cuesta">
          <thead>
            <tr><th>Coste</th><th className="num">Por {unidad}</th><th className="num">Deja</th><th className="num">Margen</th>{!!objetivo && <th className="num">Con un {tantoPorCiento(objetivo)} de margen</th>}</tr>
          </thead>
          <tbody>{costes.map((c) => <Fila key={`${c.clase}|${c.proveedorId ?? ""}`} c={c} venta={venta} objetivo={objetivo} onVender={onVender} />)}</tbody>
        </table>
      </div>
      {datos.existencias > 0 && datos.valor > 0 && <p className="nota-campo">Hay {cantidadCon(datos.existencias, unidad)}, que {datos.existencias === 1 ? "vale" : "valen"} {eur(datos.valor)}.</p>}
    </>
  );
}

function Fila({ c, venta, objetivo, onVender }: { c: CosteArticulo; venta: number | null; objetivo: number | null; onVender?: (precio: number) => void }) {
  const m = margen(venta, c.importe);
  const precio = objetivo ? precioConMargen(c.importe, objetivo) : null;
  const detalle = c.clase === "UltimaCompra" ? [c.fecha && fecha(c.fecha), c.detalle].filter(Boolean).join(" · ") : c.habitual ? "Proveedor habitual" : "";
  return (
    <tr>
      <td>
        <span>
          {c.clase === "Proveedor" ? c.detalle : CLASES_COSTE[c.clase]}
          {c.deValoracion && <span className="pill info">Valora las existencias</span>}
          {detalle && <span className="dato-menor">{detalle}</span>}
        </span>
      </td>
      <td className="num" data-titulo="Cuesta">{eurPrecio(c.importe)}</td>
      <td className="num" data-titulo="Deja">{m === null ? "—" : <span className={m < 0 ? "neg" : undefined}>{eurPrecio((venta ?? 0) - c.importe)}</span>}</td>
      <td className="num" data-titulo="Margen">{m === null ? "—" : <span className={m < 0 ? "neg" : undefined}>{tantoPorCiento(m)}</span>}</td>
      {!!objetivo && (
        <td className="num" data-titulo={`Con un ${tantoPorCiento(objetivo)}`}>
          {precio === null ? "—" : !onVender || precio === venta ? eurPrecio(precio) : <button type="button" className="btn small secondary" onClick={() => onVender(precio)}>Vender a {eurPrecio(precio)}</button>}
        </td>
      )}
    </tr>
  );
}
