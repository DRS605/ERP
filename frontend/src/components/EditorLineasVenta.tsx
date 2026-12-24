import { useMemo, type Dispatch, type SetStateAction } from "react";
import { NINGUNO } from "../lib/cabeceraVenta";
import { vanAparte, type ControlCargos, type LineaPorCalcular } from "../lib/cargosVenta";
import { cantidad, eur, fecha as fechaCorta } from "../lib/format";
import type { IvaRegimen } from "../lib/regimenIva";
import type { ArticuloLeido } from "../lib/codigosBarras";
import { etiquetaCorta, impuestosDeVenta, ivaGeneral, nombreImpuesto, type Impuesto } from "../lib/impuestos";
import { useMonedaEnUso } from "../lib/moneda";
import { cuotaPlastico, kgPlastico } from "../lib/plastico";
import { redondear } from "../lib/redondeo";
import { conElSuyo, usePreciosVenta, type PrecioDeLinea } from "../lib/preciosVenta";
import { explicaPrecio, textoPrecio } from "../lib/tarifas";
import { CargosDocumento, NotaCargos, TotalesEscritos } from "./CargosDocumento";
import { LectorCodigos } from "./LectorCodigos";
import { SelectorIva } from "./SelectorIva";

// Editor de líneas de todos los documentos de venta (presupuestos, pedidos, facturas y periódicas): el artículo
// rellena la descripción y el IVA; el precio y el descuento son los que le tocan al cliente ese día por esa
// cantidad, y se dice de dónde salen. Controlado: el padre tiene las líneas y construye el cuerpo de la petición.
// Si el cliente tiene un régimen de IVA especial (intracomunitario, exportación, exento, ISP), las
// líneas que llevarían cuota van con el IVA del régimen, como hará el servidor al guardar.

export interface LineaVenta extends PrecioDeLinea {
  precioUnitario: number;
  descripcion: string;
  codigoIva: string;
  /** En una periódica: cada factura lleva el precio que toque el día que se emita. */
  segunTarifa?: boolean;
}
export interface ProductoOpcion {
  id: string;
  nombre: string;
  referencia: string | null;
  precioUnitario: number;
  codigoIva: string;
  tipo?: string;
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

/** La línea de un documento guardado: su precio es el que se acordó, sin sus cargos y abonos, y se queda aunque la tarifa del cliente haya cambiado. */
export const lineaGuardada = (l: { productoId?: string | null; descripcion: string; cantidad: number; precioUnitario: number; precioSinCargos?: number; porcentajeDescuento: number; codigoIva: string; segunTarifa?: boolean }): LineaVenta => {
  const precio = l.precioSinCargos ?? l.precioUnitario;
  return {
    productoId: l.productoId ?? "", descripcion: l.descripcion, cantidad: l.cantidad, precioUnitario: precio, descuento: l.porcentajeDescuento, codigoIva: l.codigoIva,
    aMano: !l.segunTarifa, acordado: { precio, descuento: l.porcentajeDescuento }, segunTarifa: l.segunTarifa,
  };
};

/**
 * Código de IVA con el que se guardará la línea: el del régimen del cliente si la línea llevaría cuota
 * (igual que el servidor); si no, el suyo.
 */
export function codigoIvaEfectivo(codigoIva: string, impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null): string {
  if (!ivaRegimen) return codigoIva;
  const pct = impuestos.find((i) => i.codigo === codigoIva)?.porcentaje ?? 0;
  return pct > 0 ? ivaRegimen.codigo : codigoIva;
}

/**
 * Los totales de las líneas que se están escribiendo, redondeados línea a línea como al guardar. Con `recargo`, también el de equivalencia, que solo grava entregas de bienes
 * con IVA: ni servicios, ni líneas exentas, ni artículos sin recargo en su ficha. El impuesto de los envases de plástico que fabrica la
 * empresa lo añade la factura, en una línea por cada IVA; con `oferta` solo se calcula, porque el presupuesto y el pedido van sin él.
 */
export function totalesLineas(lineas: LineaVenta[], impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null, recargo?: readonly ProductoOpcion[], oferta = false) {
  const tipos = new Map<string, { porcentaje: number; recargoEquivalencia?: number }>(impuestos.map((i) => [i.codigo, i]));
  if (ivaRegimen) tipos.set(ivaRegimen.codigo, { porcentaje: ivaRegimen.porcentaje });
  let base = 0;
  let iva = 0;
  let rec = 0;
  const plasticos = new Map<string, { kg: number; iva: number; rec: number }>();
  for (const l of lineas) {
    if (!l.descripcion.trim() && !l.productoId) continue;
    const b = redondear((Number(l.cantidad) || 0) * (Number(l.precioUnitario) || 0) * (1 - (Number(l.descuento) || 0) / 100));
    const tipo = tipos.get(codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen));
    base += b;
    iva += redondear(b * ((tipo?.porcentaje ?? 0) / 100));
    const articulo = recargo?.find((p) => p.id === l.productoId);
    const suRecargo = recargo && tipo && tipo.porcentaje > 0 && articulo?.tipo !== "Servicio" && !articulo?.sinRecargo ? tipo.recargoEquivalencia ?? 0 : 0;
    rec += redondear(b * (suRecargo / 100));
    if (l.productoId && l.tarifa?.kgPlastico) {
      const clave = `${codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen)}|${suRecargo}`;
      const grupo = plasticos.get(clave) ?? { kg: 0, iva: tipo?.porcentaje ?? 0, rec: suRecargo };
      plasticos.set(clave, { ...grupo, kg: grupo.kg + (Number(l.cantidad) || 0) * l.tarifa.kgPlastico });
    }
  }
  const plastico = { kg: 0, cuota: 0, iva: 0, rec: 0 };
  for (const g of plasticos.values()) {
    const cuota = cuotaPlastico(g.kg);
    plastico.kg += kgPlastico(g.kg);
    plastico.cuota += cuota;
    plastico.iva += redondear(cuota * (g.iva / 100));
    plastico.rec += redondear(cuota * (g.rec / 100));
  }
  if (!oferta) [base, iva, rec] = [base + plastico.cuota, iva + plastico.iva, rec + plastico.rec];
  [base, iva, rec] = [redondear(base), redondear(iva), redondear(rec)];
  return { base, iva, rec, total: redondear(base + iva + rec), plastico };
}

export function lineasUtiles(lineas: LineaVenta[]) {
  return lineas.filter((l) => l.descripcion.trim() !== "" || l.productoId);
}

/**
 * Lo que se envía a la API de una línea. La que lleva el precio del cliente va sin él: lo pone el servidor, que es quien lo sabe
 * aunque la pantalla aún lo esté pidiendo.
 */
export const cuerpoLinea = (l: LineaVenta, codigoIva = l.codigoIva) => {
  const elSuyo = !!l.productoId && !l.aMano;
  return {
    // El nombre del artículo no se manda: el servidor pone el que le da el cliente aunque la pantalla aún lo esté pidiendo.
    productoId: l.productoId || null, descripcion: (l.productoId && l.descripcion === l.nombreArticulo ? "" : l.descripcion.trim()) || null, cantidad: Number(l.cantidad) || 0, codigoIva,
    precioUnitario: elSuyo ? null : Number(l.precioUnitario) || 0, porcentajeDescuento: elSuyo ? null : Number(l.descuento) || 0,
  };
};
/** Todas las líneas como se mandan, también las que están en blanco, para calcular el documento con sus cargos y abonos. */
export const lineasPorCalcular = (lineas: LineaVenta[], impuestos: readonly Impuesto[], ivaRegimen?: IvaRegimen | null): LineaPorCalcular[] =>
  lineas.map((l) => cuerpoLinea(l, codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen)));

/**
 * Las líneas con el artículo leído por su código: suma a la que ya lo lleva (si no se le ha puesto otro precio a mano) o lo añade,
 * en la primera línea vacía si la hay. La cantidad va en la unidad base del artículo: una caja de 6 son 6.
 */
export function conArticuloLeido<L extends LineaVenta>(lineas: L[], leido: ArticuloLeido): L[] {
  const { producto: p, cantidad: unidades } = leido;
  const suya = lineas.findIndex((l) => l.productoId === p.id && !l.aMano);
  if (suya >= 0) return lineas.map((l, i) => (i === suya ? { ...l, cantidad: (Number(l.cantidad) || 0) + unidades } : l));
  const nueva = { ...lineaVentaVacia, productoId: p.id, descripcion: leido.delCliente?.nombre ?? p.nombre, nombreArticulo: p.nombre, cantidad: unidades, precioUnitario: p.precioUnitario, codigoIva: p.codigoIva || "IVA21" } as L;
  const vacia = lineas.findIndex((l) => !l.productoId && !l.descripcion.trim());
  return vacia >= 0 ? lineas.map((l, i) => (i === vacia ? { ...l, ...nueva } : l)) : [...lineas, nueva];
}

interface Props {
  value: LineaVenta[];
  onChange: Dispatch<SetStateAction<LineaVenta[]>>;
  productos: ProductoOpcion[];
  impuestos: Impuesto[];
  /** De quién son los precios; vacío: los de una venta sin cliente. */
  clienteId: string;
  /** El día de los precios; vacío: hoy. */
  fecha?: string;
  /** IVA que impone el régimen del cliente elegido (null = régimen general). */
  ivaRegimen?: IvaRegimen | null;
  conRecargo?: boolean;
  /** Deja elegir en cada línea que lleve el precio del día en que se emita cada factura. */
  periodica?: boolean;
  /** Un presupuesto o un pedido: el impuesto de los envases de plástico se avisa, pero no suma hasta la factura. */
  oferta?: boolean;
  /** Sus cargos y abonos. Sin valor en los documentos que no los llevan. */
  cargos?: ControlCargos;
}

export function EditorLineasVenta({ value, onChange, productos, impuestos, clienteId, fecha = "", ivaRegimen, conRecargo, periodica, oferta, cargos }: Props) {
  // Las facturas periódicas van siempre a su cliente, aunque lo que compra se facture a otro.
  usePreciosVenta(value, onChange, clienteId, fecha, clienteId ? NINGUNO : undefined);
  const totales = useMemo(() => totalesLineas(value, impuestos, ivaRegimen, conRecargo ? productos : undefined, oferta), [value, impuestos, ivaRegimen, conRecargo, productos, oferta]);
  const deVenta = useMemo(() => impuestosDeVenta(impuestos), [impuestos]);
  const impuesto = nombreImpuesto([...lineasUtiles(value).map((l) => l.codigoIva), ...vanAparte(cargos?.lista).map((c) => c.codigoIva)].map((codigo) => codigoIvaEfectivo(codigo, impuestos, ivaRegimen)));

  function setLinea(i: number, cambios: Partial<LineaVenta>) {
    onChange((ls) => ls.map((x, j) => (j === i ? { ...x, ...cambios } : x)));
  }
  function elegirProducto(i: number, id: string) {
    const p = productos.find((x) => x.id === id);
    const otro = { aMano: false, acordado: undefined, tarifa: undefined };
    if (!p) {
      setLinea(i, { productoId: "", segunTarifa: false, ...otro });
      return;
    }
    setLinea(i, { productoId: id, descripcion: p.nombre, nombreArticulo: p.nombre, precioUnitario: p.precioUnitario, descuento: 0, codigoIva: p.codigoIva || ivaGeneral(impuestos), ...otro });
  }

  return (
    <div style={{ marginTop: 14 }}>
      <LectorCodigos uso="Venta" clienteId={clienteId} onLeido={(l) => { onChange((ls) => conArticuloLeido(ls, l)); }} />
      <div className="linea-venta titulos">
        <span>Artículo / descripción</span><span className="num">Cantidad</span><span className="num">Precio</span><span className="num">Dto. %</span><span className="num">IVA</span><span />
      </div>
      {value.map((l, i) => {
        const fijo = l.segunTarifa || (!!l.productoId && l.tarifa?.permiteCambiar === false);
        const porque = l.segunTarifa ? "Cada factura lleva el precio del día en que se emita" : fijo ? "Su tarifa no deja cambiar el precio en los documentos" : undefined;
        const n = i + 1;
        const conCargos = cargos?.linea(i);
        return (
          <div key={i} className="linea-venta">
            <div className="articulo">
              {productos.length > 0 && (
                <select aria-label={`Artículo de la línea ${n}`} value={l.productoId} onChange={(e) => elegirProducto(i, e.target.value)}>
                  <option value="">Artículo libre…</option>
                  {productosDeVenta(productos, l.productoId).map((p) => (<option key={p.id} value={p.id}>{p.referencia ? `${p.referencia} · ` : ""}{p.nombre}</option>))}
                </select>
              )}
              <input aria-label="Descripción" value={l.descripcion} onChange={(e) => setLinea(i, { descripcion: e.target.value })} />
            </div>
            <input type="number" step="any" aria-label={`Cantidad de la línea ${n}`} value={l.cantidad} onChange={(e) => setLinea(i, { cantidad: Number(e.target.value) })} />
            <input type="number" step="any" aria-label={`Precio de la línea ${n}`} disabled={fijo} title={porque} value={l.precioUnitario} onChange={(e) => setLinea(i, { precioUnitario: Number(e.target.value), aMano: true })} />
            <input type="number" step="any" aria-label={`Descuento de la línea ${n}`} disabled={fijo} title={porque} value={l.descuento} onChange={(e) => setLinea(i, { descuento: Number(e.target.value), aMano: true })} />
            {ivaRegimen && codigoIvaEfectivo(l.codigoIva, impuestos, ivaRegimen) === ivaRegimen.codigo ? (
              <select value={ivaRegimen.codigo} disabled aria-label={`IVA de la línea ${n}`} title={`${ivaRegimen.nombre} (${ivaRegimen.codigo})`}>
                <option value={ivaRegimen.codigo}>{etiquetaCorta(ivaRegimen)}</option>
              </select>
            ) : (
              <SelectorIva corto valor={l.codigoIva} opciones={deVenta} nombre={`IVA de la línea ${n}`} onCambio={(codigoIva) => setLinea(i, { codigoIva })} />
            )}
            <button className="btn small secondary" type="button" aria-label="Quitar línea" onClick={() => onChange((ls) => (ls.length > 1 ? ls.filter((_, j) => j !== i) : ls))}>×</button>
            {l.productoId && (l.tarifa || periodica) && (
              <NotaPrecio linea={l} onPoner={() => { const t = l.tarifa; if (t) onChange((ls) => ls.map((x, j) => (j === i ? conElSuyo(x, t) : x))); }}>
                {periodica && (
                  <label>
                    <input type="checkbox" checked={!!l.segunTarifa} onChange={(e) => { const si = e.target.checked; onChange((ls) => ls.map((x, j) => (j !== i ? x : si && x.tarifa ? { ...conElSuyo(x, x.tarifa), segunTarifa: true } : { ...x, segunTarifa: si, aMano: si ? false : x.aMano }))); }} />
                    Según tarifa en cada emisión
                  </label>
                )}
              </NotaPrecio>
            )}
            {!!conCargos?.cargos.length && <div className="nota-precio"><NotaCargos precio={conCargos.precioUnitario} cargos={conCargos.cargos} /></div>}
          </div>
        );
      })}
      <button className="btn small ghost" type="button" onClick={() => onChange((ls) => [...ls, lineaNueva(ivaGeneral(impuestos))])}>+ Añadir línea</button>
      {ivaRegimen && (
        <p className="aviso" role="note">IVA según el régimen del cliente: {ivaRegimen.nombre} ({ivaRegimen.codigo}, {ivaRegimen.porcentaje} %).</p>
      )}
      {cargos && <CargosDocumento control={cargos} impuestos={impuestos} ivaRegimen={ivaRegimen} />}
      <TotalesEscritos totales={totales} previstos={cargos?.previstos} alDia={cargos?.alDia} impuesto={impuesto} plastico={oferta ? undefined : totales.plastico} />
      {totales.plastico.cuota > 0 && (
        <p className="nota-totales" role="note">
          {oferta ? "En la factura se añaden" : "La base incluye"} {eur(totales.plastico.cuota)} del impuesto de los envases de plástico, por {cantidad(totales.plastico.kg)} kg.
        </p>
      )}
    </div>
  );
}

/** De dónde sale el precio de la línea y, si se ha puesto otro, cuál le toca. */
export function NotaPrecio({ linea, onPoner, children }: { linea: Pick<PrecioDeLinea, "tarifa" | "aMano">; onPoner: () => void; children?: React.ReactNode }) {
  const t = linea.tarifa;
  const { divisa } = useMonedaEnUso();
  return (
    <div className="nota-precio">
      {t && (
        <span>
          {explicaPrecio(t)}
          {t.cantidadDesde > 0 && `, desde ${cantidad(t.cantidadDesde)}`}
          {t.hasta && `, hasta el ${fechaCorta(t.hasta)}`}
          {linea.aMano && `: ${textoPrecio({ precio: t.precioSinDescuento, descuento: t.descuentoPorcentaje, variacion: 0 }, divisa)}`}
        </span>
      )}
      {t && linea.aMano && <button type="button" className="enlace" onClick={onPoner}>Poner su precio</button>}
      {t?.delCliente && <span>Su ref. {t.delCliente.codigo}</span>}
      {t?.faltaCambio && <span className="mal">Tiene un precio en {t.faltaCambio} que no se aplica: ese día no hay tipo de cambio.</span>}
      {children}
    </div>
  );
}

/** Una fila de los totales de un documento. */
export function TotalDocumento({ etiqueta, valor, fuerte }: { etiqueta: string; valor: string; fuerte?: boolean }) {
  return (
    <div style={{ display: "flex", justifyContent: "space-between", padding: "6px 0", borderTop: fuerte ? "1px solid var(--line)" : undefined, fontWeight: fuerte ? 750 : 400 }}>
      <span className={fuerte ? undefined : "muted"}>{etiqueta}</span>
      <span>{valor}</span>
    </div>
  );
}
