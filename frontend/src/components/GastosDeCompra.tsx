import { eur, fecha } from "../lib/format";
import { usePorId } from "../lib/porId";

interface Gasto { id: string; concepto: string; fecha: string; numeroFacturaProveedor: string | null; baseImponible: number; codigoIva: string; cuotaIva: number; retencionIrpf: number; total: number; estado: string }

/** Las facturas del proveedor registradas desde un pedido o un albarán. */
export function GastosDeCompra({ ids }: { ids: string[] }) {
  const leidos = usePorId<Gasto>(ids, (id) => `/gastos/${id}`);
  const gastos = ids.map((id) => leidos.get(id)).filter((g): g is Gasto => !!g);
  return gastos.length === 0 ? null : (
    <>
      <h3 className="seccion-ficha">Facturas</h3>
      <div className="tabla-desplazable">
        <table className="tabla-ficha" aria-label="Facturas">
          <thead><tr><th>Nº factura del proveedor</th><th>Fecha</th><th>Impuesto</th><th className="num">Base</th><th className="num">Cuota</th><th className="num">Retención</th><th className="num">Total</th></tr></thead>
          <tbody>
            {gastos.map((g) => (
              <tr key={g.id}>
                <td data-titulo="Nº factura del proveedor">{g.numeroFacturaProveedor ? <span className="mono">{g.numeroFacturaProveedor}</span> : g.concepto}{g.estado === "Anulado" && <> <span className="pill err">Anulada</span></>}</td>
                <td data-titulo="Fecha">{fecha(g.fecha)}</td><td data-titulo="Impuesto">{g.codigoIva}</td><td data-titulo="Base" className="num">{eur(g.baseImponible)}</td><td data-titulo="Cuota" className="num">{eur(g.cuotaIva)}</td>
                <td data-titulo="Retención" className="num">{g.retencionIrpf ? eur(g.retencionIrpf) : ""}</td><td data-titulo="Total" className="num"><strong>{eur(g.total)}</strong></td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    </>
  );
}
