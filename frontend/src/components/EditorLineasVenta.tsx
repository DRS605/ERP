import { useMemo } from "react";
import { eur } from "../lib/format";

// Editor de líneas de documento de venta (presupuestos, pedidos, facturas): selector de artículo
// que rellena descripción/precio/IVA desde el catálogo, descuento por línea, IVA elegible y
// totales en vivo. Controlado: el padre tiene las líneas y construye el cuerpo de la petición.

export interface LineaVenta {
  productoId: string;
  descripcion: string;
  cantidad: number;
  precioUnitario: number;
  descuento: number;
  codigoIva: string;
}
export interface ProductoOpcion {
  id: string;
  nombre: string;
  referencia: string | null;
  precioUnitario: number;
  codigoIva: string;
}
export interface ImpuestoOpcion {
  codigo: string;
  nombre: string;
  porcentaje: number;
}

export const IVA_FALLBACK: ImpuestoOpcion[] = [
  { codigo: "IVA21", nombre: "IVA general", porcentaje: 21 },
  { codigo: "IVA10", nombre: "IVA reducido", porcentaje: 10 },
  { codigo: "IVA4", nombre: "IVA superreducido", porcentaje: 4 },
  { codigo: "IVA0", nombre: "Exento", porcentaje: 0 },
];
export const lineaVentaVacia: LineaVenta = { productoId: "", descripcion: "", cantidad: 1, precioUnitario: 0, descuento: 0, codigoIva: "IVA21" };

export function totalesLineas(lineas: LineaVenta[], impuestos: ImpuestoOpcion[]) {
  const pct = new Map(impuestos.map((i) => [i.codigo, i.porcentaje]));
  let base = 0;
  let iva = 0;
  for (const l of lineas) {
    if (!l.descripcion.trim() && !l.productoId) continue;
    const b = (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100);
    base += b;
    iva += b * ((pct.get(l.codigoIva) ?? 0) / 100);
  }
  return { base, iva, total: base + iva };
}

export function lineasUtiles(lineas: LineaVenta[]) {
  return lineas.filter((l) => l.descripcion.trim() !== "" || l.productoId);
}

interface Props {
  value: LineaVenta[];
  onChange: (lineas: LineaVenta[]) => void;
  productos: ProductoOpcion[];
  impuestos: ImpuestoOpcion[];
}

export function EditorLineasVenta({ value, onChange, productos, impuestos }: Props) {
  const totales = useMemo(() => totalesLineas(value, impuestos), [value, impuestos]);

  function setLinea(i: number, cambios: Partial<LineaVenta>) {
    onChange(value.map((x, j) => (j === i ? { ...x, ...cambios } : x)));
  }
  function elegirProducto(i: number, id: string) {
    const p = productos.find((x) => x.id === id);
    if (!p) {
      setLinea(i, { productoId: "" });
      return;
    }
    setLinea(i, { productoId: id, descripcion: p.nombre, precioUnitario: p.precioUnitario, codigoIva: p.codigoIva || "IVA21" });
  }

  return (
    <div style={{ marginTop: 14 }}>
      <div style={{ display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, fontSize: 11.5, color: "var(--muted)", padding: "0 2px 4px" }}>
        <span>Artículo / descripción</span><span className="num">Cant.</span><span className="num">Precio</span><span className="num">Dto%</span><span className="num">IVA</span><span />
      </div>
      {value.map((l, i) => (
        <div key={i} style={{ display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, marginBottom: 6 }}>
          <div>
            {productos.length > 0 && (
              <select value={l.productoId} onChange={(e) => elegirProducto(i, e.target.value)} style={{ marginBottom: 4, fontSize: 12.5 }}>
                <option value="">Artículo libre…</option>
                {productos.map((p) => (<option key={p.id} value={p.id}>{p.referencia ? `${p.referencia} · ` : ""}{p.nombre}</option>))}
              </select>
            )}
            <input placeholder="Descripción" value={l.descripcion} onChange={(e) => setLinea(i, { descripcion: e.target.value })} />
          </div>
          <input type="number" value={l.cantidad} onChange={(e) => setLinea(i, { cantidad: Number(e.target.value) })} />
          <input type="number" step="0.0001" value={l.precioUnitario} onChange={(e) => setLinea(i, { precioUnitario: Number(e.target.value) })} />
          <input type="number" value={l.descuento} onChange={(e) => setLinea(i, { descuento: Number(e.target.value) })} />
          <select value={l.codigoIva} onChange={(e) => setLinea(i, { codigoIva: e.target.value })}>
            {impuestos.map((im) => (<option key={im.codigo} value={im.codigo}>{im.porcentaje}%</option>))}
          </select>
          <button className="btn small secondary" type="button" aria-label="Quitar línea" onClick={() => onChange(value.length > 1 ? value.filter((_, j) => j !== i) : value)}>×</button>
        </div>
      ))}
      <button className="btn small ghost" type="button" onClick={() => onChange([...value, { ...lineaVentaVacia }])}>+ Añadir línea</button>

      <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
        <Tot etiqueta="Base imponible" valor={eur(totales.base)} />
        <Tot etiqueta="IVA" valor={eur(totales.iva)} />
        <Tot etiqueta="Total" valor={eur(totales.total)} fuerte />
      </div>
    </div>
  );
}

function Tot({ etiqueta, valor, fuerte }: { etiqueta: string; valor: string; fuerte?: boolean }) {
  return (
    <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0", borderTop: fuerte ? "1px solid var(--line)" : undefined, fontWeight: fuerte ? 750 : 400 }}>
      <span className={fuerte ? undefined : "muted"}>{etiqueta}</span>
      <span>{valor}</span>
    </div>
  );
}
