import { useEffect, useState } from "react";
import { api } from "../lib/cliente";
import { eurPrecio, fecha } from "../lib/format";
import { DECIMALES_PRECIO } from "../lib/pedidosCompra";
import { Modal } from "./Modal";

/** Un artículo que se le suele comprar (GET /compras/sugerencias/proveedor/{id}/articulos). El último precio, con sus descuentos y en euros. */
interface Habitual { productoId: string; descripcion: string; veces: number; ultimoPrecio: number; ultimaFecha: string; unidad: string | null }
export interface HabitualPedido { productoId: string; descripcion: string; cantidad: string; unidad: string | null }

/** Los artículos que se le han comprado antes al proveedor, del más pedido al que menos, para poner de una vez cuánto se quiere de cada uno. */
export function ArticulosHabituales({ proveedorId, puestos, documento = "pedido", onAnadir, onCerrar }: { proveedorId: string; /** Los que ya están en el documento. */ puestos: string[]; documento?: "pedido" | "albarán" | "factura"; onAnadir: (articulos: HabitualPedido[]) => void; onCerrar: () => void }) {
  const [lista, setLista] = useState<Habitual[] | null>(null);
  const [cantidades, setCantidades] = useState<Record<string, string>>({});
  useEffect(() => {
    let vigente = true;
    api.get<Habitual[]>(`/compras/sugerencias/proveedor/${proveedorId}/articulos?limite=100`).then((l) => vigente && setLista(Array.isArray(l) ? l : [])).catch(() => vigente && setLista([]));
    return () => {
      vigente = false;
    };
  }, [proveedorId]);
  function anadir() {
    const elegidos = (lista ?? []).filter((a) => Number(cantidades[a.productoId]) > 0);
    if (elegidos.length === 0) throw new Error("Indica la cantidad de algún artículo.");
    onAnadir(elegidos.map((a) => ({ productoId: a.productoId, descripcion: a.descripcion, unidad: a.unidad, cantidad: cantidades[a.productoId] })));
  }
  return (
    <Modal titulo="Artículos habituales del proveedor" ancho={860} textoGuardar={documento === "factura" ? "Añadir a la factura" : `Añadir al ${documento}`} onCerrar={onCerrar} onGuardar={lista?.length ? anadir : undefined}>
      {lista === null ? <p className="muted">Cargando…</p> : lista.length === 0 ? <p className="vacio-ficha">Sin compras anteriores.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha" aria-label="Artículos habituales">
            <thead><tr><th>Artículo</th><th className="num">Pedidos</th><th>Última compra</th><th className="num">Último precio</th><th className="num">Cantidad</th></tr></thead>
            <tbody>
              {lista.map((a) => (
                <tr key={a.productoId}>
                  <td data-titulo="Artículo"><div>{a.descripcion}{puestos.includes(a.productoId) && <span className="dato-menor">Incluido en el pedido</span>}</div></td>
                  <td data-titulo="Pedidos" className="num">{a.veces}</td>
                  <td data-titulo="Última compra">{fecha(a.ultimaFecha)}</td>
                  <td data-titulo="Último precio" className="num">{eurPrecio(a.ultimoPrecio, DECIMALES_PRECIO)}{a.unidad && `/${a.unidad}`}</td>
                  <td data-titulo="Cantidad" className="num">
                    <span className="cantidad-unidad"><input className="num" type="number" step="any" min="0" aria-label={`Cantidad de ${a.descripcion}`} value={cantidades[a.productoId] ?? ""} onChange={(e) => { const valor = e.target.value; setCantidades((antes) => ({ ...antes, [a.productoId]: valor })); }} />{a.unidad}</span>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </Modal>
  );
}
