import type { FacturaCompra } from "../lib/facturasCompra";
import { eur, fecha } from "../lib/format";
import { usePorId } from "../lib/porId";
import { Enlace } from "./Enlace";

/** Las facturas del proveedor registradas desde un pedido o un albarán. */
export function GastosDeCompra({ ids }: { ids: string[] }) {
  const leidos = usePorId<FacturaCompra>(ids, (id) => `/gastos/${id}`);
  const facturas = ids.map((id) => leidos.get(id)).filter((g): g is FacturaCompra => !!g);
  return facturas.length === 0 ? null : (
    <>
      <h3 className="seccion-ficha">Facturas</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Facturas">
          <thead><tr><th>Registro</th><th>Nº de factura</th><th>Fecha</th><th className="num">Base</th><th className="num">Cuota</th><th className="num">Retención</th><th className="num">Total</th></tr></thead>
          <tbody>
            {facturas.map((g) => (
              <tr key={g.id}>
                <td data-titulo="Registro"><Enlace a={`/facturas-compra/${g.id}`} className="mono entero">{g.numeroCompleto || g.concepto}</Enlace>{g.estado === "Anulado" && <> <span className="pill err">Anulada</span></>}</td>
                <td data-titulo="Nº de factura">{g.numeroFacturaProveedor && <span className="mono">{g.numeroFacturaProveedor}</span>}</td>
                <td data-titulo="Fecha">{fecha(g.fechaFactura ?? g.fecha)}</td><td data-titulo="Base" className="num">{eur(g.baseImponible)}</td><td data-titulo="Cuota" className="num">{eur(g.cuotaIva)}</td>
                <td data-titulo="Retención" className="num">{g.retencionIrpf ? eur(g.retencionIrpf) : ""}</td><td data-titulo="Total" className="num"><strong>{eur(g.total)}</strong></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
