import { useMemo } from "react";
import { eur } from "../lib/format";
import type { IvaRegimen } from "../lib/regimenIva";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { etiquetaCorta, impuestosDeVenta, ivaGeneral, nombreImpuesto, type Impuesto } from "../lib/impuestos";
import { LectorCodigos } from "./LectorCodigos";
import { SelectorIva } from "./SelectorIva";

// Editor de líneas de documento de venta (presupuestos, pedidos, facturas): selector de artículo
// que rellena descripción/precio/IVA desde el catálogo, descuento por línea, IVA elegible y
// totales en vivo. Controlado: el padre tiene las líneas y construye el cuerpo de la petición.
// Si el cliente tiene un régimen de IVA especial (intracomunitario, exportación, exento, ISP), las
// líneas que llevarían cuota van con el IVA del régimen, como hará el servidor al guardar.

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
  /** Falso en los artículos que no se venden (envases propios, materias primas…): no se ofrecen. */
  seVende?: boolean;
  /** Artículo que no lleva recargo de equivalencia aunque el cliente esté en ese régimen. */
  sinRecargo?: boolean;
}

/** Artículos que se ofrecen en una línea de venta: los que se venden, y el que ya lleva la línea. */
export const productosDeVenta = <T extends { id: string; seVende?: boolean }>(productos: T[], actual: string): T[] =>
  productos.filter((p) => p.seVende !== false || p.id === actual);

export const lineaVentaVacia: LineaVenta = { productoId: "", descripcion: "", cantidad: 1, precioUnitario: 0, descuento: 0, codigoIva: "IVA21" };
/** Una línea en blanco con el IVA general de la empresa. */
export const lineaNueva = (general: string): LineaVenta => ({ ...lineaVentaVacia, codigoIva: general });
/** Las líneas aún en blanco pasan al IVA general de la empresa cuando se conoce; las escritas no se tocan. */
export const conIvaGeneral = <L extends LineaVenta>(lineas: L[], general: string): L[] =>
  lineas.some((l) => enBlanco(l) && l.codigoIva !== general) ? lineas.map((l) => (enBlanco(l) ? { ...l, codigoIva: general } : l)) : lineas;
const enBlanco = (l: LineaVenta) => !l.productoId && !l.descripcion.trim() && !Number(l.precioUnitario);

/**
 * Código de IVA con el que se guardará la línea: el del régimen del cliente si la línea llevaría cuota
 * (igual que el servidor); si no, el suyo.
 */
export function codigoIvaEfectivo(codigoIva: string, impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null): string {
  if (!ivaRegimen) return codigoIva;
  const pct = impuestos.find((i) => i.codigo === codigoIva)?.porcentaje ?? 0;
  return pct > 0 ? ivaRegimen.codigo : codigoIva;
}

export function totalesLineas(lineas: LineaVenta[], impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null) {
  const pct = new Map(impuestos.map((i) => [i.codigo, i.porcentaje]));
  if (ivaRegimen) pct.set(ivaRegimen.codigo, ivaRegimen.porcentaje);
  let base = 0;
  let iva = 0;
  for (const l of lineas) {
    if (!l.descripcion.trim() && !l.productoId) continue;
    const b = (Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100);
    base += b;
    iva += b * ((pct.get(codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen)) ?? 0) / 100);
  }
  return { base, iva, total: base + iva };
}

export function lineasUtiles(lineas: LineaVenta[]) {
  return lineas.filter((l) => l.descripcion.trim() !== "" || l.productoId);
}

/**
 * Las líneas con el artículo leído por su código: suma a la que ya lo lleva (al mismo precio) o lo añade, en la primera
 * línea vacía si la hay. La cantidad va en la unidad base del artículo: una caja de 6 son 6.
 */
export function conArticuloLeido<L extends LineaVenta>(lineas: L[], leido: ArticuloLeido): L[] {
  const { producto: p, cantidad } = leido;
  const suya = lineas.findIndex((l) => l.productoId === p.id && Number(l.precioUnitario) === p.precioUnitario);
  if (suya >= 0) return lineas.map((l, i) => (i === suya ? { ...l, cantidad: (Number(l.cantidad) || 0) + cantidad } : l));
  const nueva = { ...lineaVentaVacia, productoId: p.id, descripcion: p.nombre, cantidad, precioUnitario: p.precioUnitario, codigoIva: p.codigoIva || "IVA21" } as L;
  const vacia = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  return vacia >= 0 ? lineas.map((l, i) => (i === vacia ? { ...l, ...nueva } : l)) : [...lineas, nueva];
}

interface Props {
  value: LineaVenta[];
  onChange: (lineas: LineaVenta[]) => void;
  productos: ProductoOpcion[];
  impuestos: Impuesto[];
  /** IVA que impone el régimen del cliente elegido (null = régimen general). */
  ivaRegimen?: IvaRegimen | null;
}

export function EditorLineasVenta({ value, onChange, productos, impuestos, ivaRegimen }: Props) {
  const totales = useMemo(() => totalesLineas(value, impuestos, ivaRegimen), [value, impuestos, ivaRegimen]);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const impuesto = nombreImpuesto(lineasUtiles(value).map((l) => codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen)));

  function setLinea(i: number, cambios: Partial<LineaVenta>) {
    onChange(value.map((x, j) => (j === i ? { ...x, ...cambios } : x)));
  }
  function elegirProducto(i: number, id: string) {
    const p = productos.find((x) => x.id === id);
    if (!p) {
      setLinea(i, { productoId: "" });
      return;
    }
    setLinea(i, { productoId: id, descripcion: p.nombre, precioUnitario: p.precioUnitario, codigoIva: p.codigoIva || ivaGeneral(impuestos) });
  }

  return (
    <div style={{ marginTop: 14 }}>
      <LectorCodigos uso="Venta" onLeido={(l) => { onChange(conArticuloLeido(value, l)); }} />
      <div style={{ marginTop: 12, display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, fontSize: 11.5, color: "var(--muted)", padding: "0 2px 4px" }}>
        <span>Artículo / descripción</span><span className="num">Cant.</span><span className="num">Precio</span><span className="num">Dto%</span><span className="num">IVA</span><span />
      </div>
      {value.map((l, i) => (
        <div key={i} style={{ display: "grid", gridTemplateColumns: "1.4fr 54px 80px 56px 76px 26px", gap: 6, marginBottom: 6 }}>
          <div>
            {productos.length > 0 && (
              <select value={l.productoId} onChange={(e) => elegirProducto(i, e.target.value)} style={{ marginBottom: 4, fontSize: 12.5 }}>
                <option value="">Artículo libre…</option>
                {productosDeVenta(productos, l.productoId).map((p) => (<option key={p.id} value={p.id}>{p.referencia ? `${p.referencia} · ` : ""}{p.nombre}</option>))}
              </select>
            )}
            <input aria-label="Descripción" value={l.descripcion} onChange={(e) => setLinea(i, { descripcion: e.target.value })} />
          </div>
          <input type="number" value={l.cantidad} onChange={(e) => setLinea(i, { cantidad: Number(e.target.value) })} />
          <input type="number" step="0.0001" value={l.precioUnitario} onChange={(e) => setLinea(i, { precioUnitario: Number(e.target.value) })} />
          <input type="number" value={l.descuento} onChange={(e) => setLinea(i, { descuento: Number(e.target.value) })} />
          {ivaRegimen && codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen) === ivaRegimen.codigo ? (
            <select value={ivaRegimen.codigo} disabled aria-label={`IVA de la línea ${i + 1}`} title={`${ivaRegimen.nombre} (${ivaRegimen.codigo})`}>
              <option value={ivaRegimen.codigo}>{etiquetaCorta(ivaRegimen)}</option>
            </select>
          ) : (
            <SelectorIva corto valor={l.codigoIva} opciones={deVenta} nombre={`IVA de la línea ${i + 1}`} onCambio={(codigoIva) => setLinea(i, { codigoIva })} />
          )}
          <button className="btn small secondary" type="button" aria-label="Quitar línea" onClick={() => onChange(value.length > 1 ? value.filter((_, j) => j !== i) : value)}>×</button>
        </div>
      ))}
      <button className="btn small ghost" type="button" onClick={() => onChange([...value, lineaNueva(ivaGeneral(impuestos))])}>+ Añadir línea</button>
      {ivaRegimen && (
        <p className="aviso" role="note">IVA según el régimen del cliente: {ivaRegimen.nombre} ({ivaRegimen.codigo}, {ivaRegimen.porcentaje} %).</p>
      )}

      <div style={{ maxWidth: 260, marginLeft: "auto", marginTop: 14 }}>
        <Tot etiqueta="Base imponible" valor={eur(totales.base)} />
        <Tot etiqueta={impuesto} valor={eur(totales.iva)} />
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
