import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, eurPrecio } from "../lib/format";
import { cantidadCon } from "../lib/unidades";

interface Necesidad {
  productoId: string; descripcion: string; demandaVenta: number; fisico: number; pendienteRecibir: number;
  aComprar: number; proveedorHabitualId: string | null; proveedorNombre: string | null; precioCompra: number;
  /** Unidad base y la de compra, con lo que hay que pedir en ella y su precio. */
  unidad?: string; unidadCompra?: string; factorCompra?: number; cantidadCompra?: number; precioUnidadCompra?: number;
}
interface EncargosGenerados { pedidos: { id: string; numeroCompleto: string }[]; sinProveedor: Necesidad[]; }

export function Aprovisionamiento() {
  const toast = useToast();
  const [necesidades, setNecesidades] = useState<Necesidad[] | null>(null);
  const [error, setError] = useState("");
  const [sel, setSel] = useState<Set<string>>(new Set());
  const [generando, setGenerando] = useState(false);

  const cargar = useCallback(() => {
    api.get<Necesidad[]>("/compras/necesidades-venta").then((n) => { setNecesidades(n); setSel(new Set(n.filter((x) => x.proveedorHabitualId).map((x) => x.productoId))); }).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  const seleccionables = useMemo(() => (necesidades ?? []).filter((n) => n.proveedorHabitualId), [necesidades]);

  function alternar(id: string) {
    setSel((prev) => { const n = new Set(prev); if (n.has(id)) n.delete(id); else n.add(id); return n; });
  }

  async function generar() {
    setGenerando(true);
    const r = await api.post<EncargosGenerados>("/compras/necesidades-venta/generar", { productoIds: [...sel] })
      .catch((e: Error) => { toast(e.message, "err"); return null; });
    setGenerando(false);
    if (!r) return;
    if (r.pedidos.length > 0) toast(`${r.pedidos.length} pedido(s) de compra generado(s).`, "ok");
    else toast("No se generó ningún pedido (revisa proveedor habitual).", "err");
    cargar();
  }

  return (
    <div>
      <div style={{ display: "flex", justifyContent: "space-between", alignItems: "center", marginBottom: 16, gap: 12, flexWrap: "wrap" }}>
        <h1 style={{ margin: 0 }}>Aprovisionamiento</h1>
        <div style={{ display: "flex", gap: 10, alignItems: "center" }}>
          {necesidades && <span className="pill">{sel.size} a encargar</span>}
          <button className="btn" onClick={generar} disabled={sel.size === 0 || generando}>Generar pedidos</button>
        </div>
      </div>
      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {necesidades === null && !error && <p className="muted">Cargando…</p>}
      {necesidades && necesidades.length === 0 && <p className="muted">No hay necesidades de compra: el stock cubre la demanda de venta.</p>}
      {necesidades && necesidades.length > 0 && (
        <div style={{ background: "var(--surface)", border: "1px solid var(--line)", borderRadius: "var(--radius)", overflow: "auto" }}>
          <table style={{ width: "100%", borderCollapse: "collapse", fontSize: 13 }}>
            <thead>
              <tr style={{ color: "var(--muted)", textAlign: "left" }}>
                <th style={{ padding: "10px 12px", width: 36 }} />
                <th style={{ padding: "10px 12px" }}>Artículo</th>
                <th style={{ padding: "10px 12px" }}>Proveedor habitual</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Demanda</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Físico</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>En camino</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Falta</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>A pedir</th>
                <th style={{ padding: "10px 12px", textAlign: "right" }}>Precio</th>
              </tr>
            </thead>
            <tbody>
              {necesidades.map((n) => {
                const puede = !!n.proveedorHabitualId;
                return (
                  <tr key={n.productoId} style={{ borderTop: "1px solid var(--line)", opacity: puede ? 1 : 0.6 }}>
                    <td style={{ padding: "8px 12px" }}>
                      <input type="checkbox" disabled={!puede} checked={sel.has(n.productoId)} onChange={() => alternar(n.productoId)} aria-label={`Encargar ${n.descripcion}`} />
                    </td>
                    <td style={{ padding: "8px 12px" }}><strong>{n.descripcion}</strong></td>
                    <td style={{ padding: "8px 12px" }}>{n.proveedorNombre || <span className="pill err">Sin proveedor</span>}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{cantidad(n.demandaVenta)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{cantidad(n.fisico)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{cantidad(n.pendienteRecibir)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{cantidadCon(n.aComprar, n.unidad)}</td>
                    <td style={{ padding: "8px 12px", textAlign: "right", fontWeight: 600 }} title={(n.factorCompra ?? 1) !== 1 ? `${n.unidadCompra} de ${cantidadCon(n.factorCompra ?? 1, n.unidad)}` : undefined}>
                      {cantidadCon(n.cantidadCompra ?? n.aComprar, n.unidadCompra ?? n.unidad)}
                    </td>
                    <td style={{ padding: "8px 12px", textAlign: "right" }}>{eurPrecio(n.precioUnidadCompra ?? n.precioCompra)}</td>
                  </tr>
                );
              })}
            </tbody>
          </table>
        </div>
      )}
      {necesidades && seleccionables.length < necesidades.length && (
        <p className="muted" style={{ fontSize: 13, marginTop: 10 }}>Los artículos sin proveedor habitual no se pueden encargar automáticamente; asígnales uno en la ficha del artículo.</p>
      )}
    </div>
  );
}
