import { useEffect, useMemo, useState, type Dispatch, type SetStateAction } from "react";
import type { Articulo } from "../lib/articulos";
import { textoCentro, type CentroCoste } from "../lib/centrosCoste";
import { api } from "../lib/cliente";
import { REPARTOS_CARGO } from "../lib/cargosVenta";
import { ORIGENES, type ConceptoLiquidado } from "../lib/conceptosAcreedor";
import { describirCuenta, type CuentaElegible } from "../lib/cuentasContables";
import { importeDeFactura, imputacionDe, lineaDeFactura, seAutoliquida, seImputa, type FacturaCompra, type ImputacionCoste, type LineaFacturaCompra, type LineaFacturaForm } from "../lib/facturasCompra";
import { cantidad } from "../lib/format";
import { etiquetaCorta, impuestosDeCompra, nombreImpuesto } from "../lib/impuestos";
import { useDinero, useMonedaEnUso } from "../lib/moneda";
import { conPropuesta, conUnidad, DECIMALES_PRECIO, ivaDeLineaCompra, leerDescuento, textoDescuento, usePropuestaCompra, type ProductoCompra, type ReglaIvaCompra } from "../lib/pedidosCompra";
import { sesion } from "../lib/sesion";
import { cantidadCon, useUnidades, type UnidadMedida } from "../lib/unidades";
import { ArticulosHabituales } from "./ArticulosHabituales";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { SelectorCentroCoste } from "./CentroCoste";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { ImputarAlbaranes } from "./ImputarAlbaranes";
import { MalDescuento, PrecioDeLinea, UnidadDeLinea, useNotasDePrecio } from "./LineasCompra";

const COLUMNAS = 7;

/** Las cuentas del plan que se pueden elegir para una línea de compra. */
export function useCuentasDeCompra(activo: boolean) {
  const [plan, setPlan] = useState<CuentaElegible[]>([]);
  useEffect(() => {
    if (!activo || !sesion.tienePermiso("contabilidad.leer")) return;
    let vigente = true;
    api.get<CuentaElegible[]>("/contabilidad/cuentas-articulo").then((l) => vigente && setPlan(Array.isArray(l) ? l : [])).catch(() => undefined);
    return () => { vigente = false; };
  }, [activo]);
  return plan;
}

interface Props {
  lineas: LineaFacturaForm[];
  onCambio: Dispatch<SetStateAction<LineaFacturaForm[]>>;
  articuloDe: (l: LineaFacturaForm) => ProductoCompra | undefined;
  proveedorId: string;
  /** El día de los precios. */
  fecha: string;
  iva: ReglaIvaCompra;
  centros: CentroCoste[];
  plan: CuentaElegible[];
  /** La que se ha calculado con lo que hay escrito, si está al día. */
  prevista?: FacturaCompra | null;
  /** Abre lo que falta por facturar de sus albaranes y pedidos o, en una rectificativa, las líneas de las facturas que corrige. */
  onRecuperar?: () => void;
  textoRecuperar?: string;
  /** Una rectificativa que abona: lo nuevo va en negativo. */
  resta?: boolean;
}

/** Las líneas de una factura de compra que se está registrando o corrigiendo. Las de un albarán o un pedido traen lo que se acordó en él; las demás, lo que propone el proveedor. */
export function LineasFacturaCompra({ lineas, onCambio, articuloDe, proveedorId, fecha: dia, iva, centros, plan, prevista, onRecuperar, textoRecuperar = "Recuperar pendiente", resta }: Props) {
  const moneda = useMonedaEnUso();
  const unidades = useUnidades() ?? [];
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  const [habituales, setHabituales] = useState(false);
  const [imputando, setImputando] = useState<LineaFacturaForm | null>(null);
  const deCompra = useMemo(() => impuestosDeCompra(iva.impuestos), [iva.impuestos]);
  // Los albaranes de esta factura: un gasto suelto de ella suele ser de su mercancía.
  const suyos = useMemo(() => [...new Set(lineas.flatMap((l) => l.guardada?.origen?.albaranId ?? (l.origen?.ruta?.startsWith("/albaranes-compra/") ? l.origen.ruta.slice("/albaranes-compra/".length) : [])))], [lineas]);
  const calculadas = prevista?.lineas.length === lineas.length ? prevista.lineas : null;
  const codigos = lineas.map((l, i) => l.codigoIva || calculadas?.[i].codigoIva || ivaDeLineaCompra(l, articuloDe(l), iva));
  const enSuMoneda = (a: ProductoCompra): ProductoCompra => (moneda.aplicado === 1 ? a : { ...a, precioCompra: moneda.aplicado ? (a.precioCompra ?? 0) * moneda.aplicado : undefined });
  function anadir(suya: LineaFacturaForm) {
    const nueva = resta ? { ...suya, cantidad: `-${suya.cantidad}` } : suya;
    onCambio((antes) => [...antes, nueva]);
    setUltima(nueva.clave);
    setBusquedas((n) => n + 1);
  }
  return (
    <>
      <div className="rejilla anadir-lineas">
        <Campo etiqueta="Añadir un artículo" id="lf_articulo" ancho={2}><BuscadorArticulo key={busquedas} id="lf_articulo" uso="Compra" onElegir={(a: Articulo) => anadir(lineaDeFactura(enSuMoneda(a)))} /></Campo>
        <div className="campo ancho-4 casilla-campo botones-lineas">
          {onRecuperar && <button type="button" className="btn small secondary" onClick={onRecuperar}>{textoRecuperar}</button>}
          {proveedorId && <button type="button" className="btn small secondary" onClick={() => setHabituales(true)}>Artículos habituales</button>}
          <button type="button" className="btn small terciario" onClick={() => anadir(lineaDeFactura())}>Línea sin artículo</button>
        </div>
      </div>
      {lineas.length === 0 ? <p className="vacio-ficha">Sin líneas.</p> : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-lineas lineas-albaran lineas-compra" aria-label="Líneas">
            <thead>
              <tr><th>Artículo o concepto</th><th className="num">Cantidad</th><th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(codigos)}</th><th className="num">Base</th><th aria-label="Acciones" /></tr>
            </thead>
            {lineas.map((l, i) => (
              <Linea key={l.clave} linea={l} n={i + 1} articulo={articuloDe(l)} nueva={l.clave === ultima} unidades={unidades} proveedorId={proveedorId} dia={dia} codigoIva={codigos[i]} impuestos={deCompra} calculada={calculadas?.[i]} centros={centros} plan={plan} onImputar={() => setImputando(l)}
                onCambio={(como) => onCambio((antes) => antes.map((x) => (x.clave === l.clave ? como(x) : x)))} onQuitar={() => onCambio((antes) => antes.filter((x) => x.clave !== l.clave))} />
            ))}
          </table>
        </div>
      )}
      <datalist id="lf_plan">{["6", "2", "3", "5"].flatMap((g) => plan.filter((c) => c.codigo.startsWith(g))).map((c) => <option key={c.codigo} value={c.codigo}>{c.nombre}</option>)}</datalist>
      {imputando && (
        <ImputarAlbaranes linea={imputando.descripcion.trim() || `Línea ${lineas.findIndex((x) => x.clave === imputando.clave) + 1}`} valor={imputacionDe(imputando) ?? undefined} suyos={suyos} onCerrar={() => setImputando(null)}
          onAceptar={(imputa) => { onCambio((antes) => antes.map((x) => (x.clave === imputando.clave ? { ...x, imputa } : x))); setImputando(null); }} />
      )}
      {habituales && (
        <ArticulosHabituales documento="factura" proveedorId={proveedorId} puestos={lineas.map((l) => l.productoId)} onCerrar={() => setHabituales(false)}
          onAnadir={(suyos) => {
            onCambio((antes) => [...antes, ...suyos.map((s): LineaFacturaForm => ({ ...lineaDeFactura(), productoId: s.productoId, descripcion: s.descripcion, cantidad: resta ? `-${s.cantidad}` : s.cantidad, unidad: s.unidad ?? "", aMano: { unidad: !!s.unidad } }))]);
            setHabituales(false);
          }} />
      )}
    </>
  );
}

const clave349 = (servicio: boolean | undefined) => `Clave ${servicio ? "I (servicios)" : "A (bienes)"} del modelo 349`;
/** Tiene algo puesto que no es lo de siempre: se ve sin tener que abrirlo. */
const conSuContabilidad = (l: LineaFacturaForm) => !!(l.cuenta || l.centroCosteId || l.deducible.trim() || l.suplido || imputacionDe(l));

function Linea({ linea: l, n, articulo, nueva, unidades, proveedorId, dia, codigoIva, impuestos, calculada, centros, plan, onImputar, onCambio, onQuitar }: {
  linea: LineaFacturaForm; n: number; articulo: ProductoCompra | undefined; nueva: boolean; unidades: UnidadMedida[]; proveedorId: string; dia: string; codigoIva: string; impuestos: ReglaIvaCompra["impuestos"];
  calculada: LineaFacturaCompra | undefined; centros: CentroCoste[]; plan: CuentaElegible[]; onImputar: () => void; onCambio: (cambio: (l: LineaFacturaForm) => LineaFacturaForm) => void; onQuitar: () => void;
}) {
  const { divisa, aplicado } = useMonedaEnUso();
  const { dinero } = useDinero();
  const [abierta, setAbierta] = useState(() => conSuContabilidad(l));
  const imputada = imputacionDe(l);
  const origen = l.origen ?? l.guardada?.origen;
  const deDocumento = !!origen || !!l.rectifica;
  const concepto = !!origen?.conceptoId;
  const enOtra = aplicado !== 1;
  const comoEstaba = !!l.guardada && Number(l.cantidad) === l.guardada.cantidad && l.unidad === (l.guardada.unidad ?? "");
  // El precio de lo que viene de un documento es el suyo; el de lo demás, el que tenga el proveedor.
  usePropuestaCompra(!l.productoId || deDocumento || comoEstaba || (enOtra && aplicado === null) ? null : {
    productoId: l.productoId, proveedorId, cantidad: Math.abs(Number(l.cantidad) || 0), unidad: l.aMano.unidad ? l.unidad : null, fecha: dia, ...(enOtra && { divisa, cambio: aplicado }),
  }, (p) => onCambio((x) => conPropuesta(x, p)), () => onCambio((x) => ({ ...x, leyendo: true })));
  const poner = (campos: Partial<LineaFacturaForm>, aMano?: LineaFacturaForm["aMano"]) =>
    onCambio((x) => ({ ...x, ...("cantidad" in campos || "precioUnitario" in campos || "descuento" in campos ? { importe: null } : {}), ...campos, aMano: { ...x.aMano, ...aMano } }));
  const nombre = l.descripcion.trim() || `la línea ${n}`;
  // Mientras se vuelve a calcular sigue siendo la operación que era: si no, el campo que se está cambiando desaparecería.
  const [operacion, setOperacion] = useState(calculada);
  if (calculada && calculada !== operacion) setOperacion(calculada);
  const autoliquida = seAutoliquida(operacion?.operacion);
  const dePrecio = useNotasDePrecio(l, proveedorId !== "", onCambio);
  const notas = [
    leerDescuento(l.descuento) === null && <MalDescuento key="dto" />,
    l.origen?.lineaAlbaranId && l.precioUnitario === "" && <span key="sinprecio" className="mal">Albarán sin precio.</span>,
    ...(deDocumento ? [] : dePrecio),
    autoliquida && <span key="isp">Impuesto autoliquidado al {cantidad(operacion!.porcentajeIva)} %{operacion!.operacion === "Intracomunitaria" && ` · ${clave349(l.servicio ?? operacion!.servicio)}`}.</span>,
  ].filter(Boolean);
  const nombreCuenta = l.cuenta.trim().length >= 3 && plan.length > 0 ? describirCuenta(l.cuenta.trim(), plan)?.nombre ?? "La cuenta no existe en el plan contable" : "";
  const ruta = l.origen?.ruta ?? (origen && "albaranId" in origen ? (origen.albaranId ? `/albaranes-compra/${origen.albaranId}` : origen.pedidoId ? `/pedidos-compra/${origen.pedidoId}` : undefined) : undefined);
  return (
    <tbody>
      <tr>
        <td data-titulo="Artículo o concepto">
          <div className="articulo-linea">
            <input aria-label={`Descripción de la línea ${n}`} maxLength={300} autoFocus={nueva && !l.productoId} value={l.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} />
            <span className="sus-referencias">
              {articulo && <Enlace a={`/productos/${articulo.id}`} className="mono">{articulo.referencia}</Enlace>}
              {!concepto && <input aria-label={`Referencia del proveedor de ${nombre}`} placeholder="Ref. proveedor" maxLength={60} value={l.referencia} onChange={(e) => poner({ referencia: e.target.value }, { referencia: true })} />}
              {origen?.documento && (ruta ? <Enlace a={ruta} className="mono entero">{origen.documento}</Enlace> : <span className="mono entero">{origen.documento}</span>)}
              <DocumentosPagados conceptos={l.liquida ?? l.guardada?.liquida} />
              {l.rectifica?.numero && <Enlace a={`/facturas-compra/${l.rectifica.facturaId}`} className="mono entero">{l.rectifica.numero}</Enlace>}
              {l.devolucion && <Enlace a={`/devoluciones-compra/${l.devolucion.id}`} className="mono entero">{l.devolucion.numero}</Enlace>}
              <button type="button" className="enlace" aria-expanded={abierta} aria-label={`Contabilización de ${nombre}`} onClick={() => setAbierta((x) => !x)}>Contabilización</button>
            </span>
          </div>
        </td>
        <td data-titulo="Cantidad" className="num">
          <span className="cantidad-unidad">
            {concepto ? cantidad(Number(l.cantidad) || 0) : (
              <input className="num" type="number" step="any" aria-label={`Cantidad de ${nombre}`} autoFocus={nueva && !!l.productoId} value={l.cantidad} onChange={(e) => poner({ cantidad: e.target.value })}
                onKeyDown={(e) => {
                  if (e.key !== "Enter") return;
                  e.preventDefault();
                  document.getElementById("lf_articulo")?.focus();
                }} />
            )}
            {!concepto && <UnidadDeLinea linea={l} nombre={nombre} articulo={articulo} fija={deDocumento} unidades={unidades} onCambio={(u) => onCambio((x) => ({ ...conUnidad(x, u, articulo), importe: null }))} />}
          </span>
        </td>
        <PrecioDeLinea linea={l} nombre={nombre} fijo={false} codigoIva={codigoIva} impuestos={impuestos} poner={poner} sinImpuesto={l.suplido ? "Suplido" : undefined} />
        <td data-titulo="Base" className="num">{dinero(importeDeFactura(l))}</td>
        <td className="acciones-fila"><button type="button" className="btn small ghost" onClick={onQuitar} aria-label={`Quitar ${nombre}`}>Quitar</button></td>
      </tr>
      {abierta && (
        <tr className="notas-linea">
          <td colSpan={COLUMNAS}>
            <div className="mas-de-linea">
              <label className="larga">Cuenta contable
                <input className="mono" inputMode="numeric" maxLength={12} list="lf_plan" aria-label={`Cuenta contable de ${nombre}`} value={l.cuenta} onChange={(e) => poner({ cuenta: e.target.value })} />
              </label>
              {centros.length > 0 && (
                <label>Centro de coste
                  <SelectorCentroCoste id={`lf_cc_${l.clave}`} centros={centros} valor={l.centroCosteId} onCambio={(centroCosteId) => poner({ centroCosteId })} vacio="Según factura" />
                </label>
              )}
              {!l.suplido && (
                <label>Cuota deducible, %
                  <input className="num" type="number" min={0} max={100} step="any" aria-label={`Cuota deducible de ${nombre}`} value={l.deducible === "" ? "100" : l.deducible} onChange={(e) => poner({ deducible: e.target.value === "100" ? "" : e.target.value })} />
                </label>
              )}
              {autoliquida && (
                <label>Tipo autoliquidado, %
                  <input className="num" type="number" min={0} max={100} step="any" aria-label={`Tipo autoliquidado de ${nombre}`} value={l.autoliquidado || String(operacion!.porcentajeIva)} onChange={(e) => poner({ autoliquidado: e.target.value })} />
                </label>
              )}
              {operacion?.operacion === "Intracomunitaria" && (
                <label>Clave del modelo 349
                  <select aria-label={`Clave del modelo 349 de ${nombre}`} value={(l.servicio ?? operacion.servicio) ? "I" : "A"} onChange={(e) => poner({ servicio: e.target.value === "I" })}>
                    <option value="A">A · Bienes</option>
                    <option value="I">I · Servicios</option>
                  </select>
                </label>
              )}
              {!l.productoId && !deDocumento && (
                <label className="casilla"><input type="checkbox" checked={l.suplido} onChange={(e) => poner({ suplido: e.target.checked, ...(e.target.checked && { codigoIva: "", deducible: "", imputa: undefined }) })} /> Suplido</label>
              )}
              {seImputa(l) && (
                <label>Imputación al coste
                  <button type="button" className="btn small secondary" aria-label={`Imputación al coste de ${nombre}`} onClick={onImputar}>{imputada ? resumenImputacion(imputada) : "Seleccionar albaranes"}</button>
                </label>
              )}
            </div>
            {imputada && seImputa(l) && <Imputada imputacion={imputada} />}
            {nombreCuenta && <span className={/no existe/.test(nombreCuenta) ? "mal" : undefined}>{l.cuenta.trim()} · {nombreCuenta}.</span>}
          </td>
        </tr>
      )}
      {notas.length > 0 && <tr className="notas-linea"><td colSpan={COLUMNAS}>{notas}</td></tr>}
    </tbody>
  );
}

const comoSeReparte = (i: ImputacionCoste) => (REPARTOS_CARGO.find((r) => r.valor === i.reparto)?.nombre ?? "").replace("Repartido por", "por");
const resumenImputacion = (i: ImputacionCoste) => `${i.albaranes.length} ${i.albaranes.length === 1 ? "albarán" : "albaranes"} · ${comoSeReparte(i)}`;

/** Los albaranes a cuyo coste de entrada se carga una línea. */
export function Imputada({ imputacion: i }: { imputacion: ImputacionCoste }) {
  const [todos, setTodos] = useState(false);
  const vistos = todos ? i.albaranes : i.albaranes.slice(0, A_LA_VISTA);
  return (
    <span className="dato-menor">Imputado al coste {comoSeReparte(i)}:{" "}
      {vistos.map((a, n) => <span key={a.id}>{n > 0 && ", "}<Enlace a={`/albaranes-compra/${a.id}`} className="mono entero">{a.numero}</Enlace></span>)}
      {vistos.length < i.albaranes.length && <> <button type="button" className="enlace" onClick={() => setTodos(true)}>y {i.albaranes.length - vistos.length} más</button></>}
    </span>
  );
}

/** Los documentos de los conceptos adicionales que paga una línea. */
function DocumentosPagados({ conceptos }: { conceptos: ConceptoLiquidado[] | undefined }) {
  const [todos, setTodos] = useState(false);
  const documentos = [...new Map((conceptos ?? []).map((c) => [c.documentoId, c])).values()];
  const vistos = todos ? documentos : documentos.slice(0, A_LA_VISTA);
  return (
    <>
      {vistos.map((c) => <Enlace key={c.documentoId} a={`${ORIGENES[c.origen].ruta}/${c.documentoId}`} className="mono entero">{ORIGENES[c.origen].nombre}{c.documento}</Enlace>)}
      {vistos.length < documentos.length && <button type="button" className="enlace" onClick={() => setTodos(true)}>y {documentos.length - vistos.length} más</button>}
    </>
  );
}
const A_LA_VISTA = 4;

/** Las líneas de una factura que no se está corrigiendo. */
export function LineasFacturaLeidas({ factura: f, centros, plan }: { factura: FacturaCompra; centros: CentroCoste[]; plan: CuentaElegible[] }) {
  const { dinero, unitario } = useDinero();
  const centro = (id: string | null) => { const suyo = centros.find((c) => c.id === id); return suyo && textoCentro(suyo); };
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas">
        <thead><tr><th>Artículo o concepto</th><th className="num">Cantidad</th><th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(f.lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th></tr></thead>
        <tbody>
          {f.lineas.map((l) => {
            const contable = [
              l.cuenta && `Cuenta ${l.cuenta}${plan.length > 0 && describirCuenta(l.cuenta, plan) ? ` · ${describirCuenta(l.cuenta, plan)!.nombre}` : ""}`, centro(l.centroCosteId), l.porcentajeDeducible < 100 && `Cuota deducible al ${cantidad(l.porcentajeDeducible)} %`,
              seAutoliquida(l.operacion) && `Impuesto autoliquidado al ${cantidad(l.porcentajeIva)} %`, l.operacion === "Intracomunitaria" && clave349(l.servicio),
            ].filter(Boolean).join(" · ");
            const x = l.origen;
            const ruta = x?.albaranId ? `/albaranes-compra/${x.albaranId}` : x?.pedidoId ? `/pedidos-compra/${x.pedidoId}` : null;
            return (
              <tr key={l.id}>
                <td data-titulo="Artículo o concepto">
                  <div>
                    {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                    {l.referenciaProveedor && <span className="dato-menor">Ref. proveedor <span className="mono">{l.referenciaProveedor}</span></span>}
                    {l.rectifica && (f.rectificacion?.facturas.length ?? 0) > 1 && <span className="dato-menor"><Enlace a={`/facturas-compra/${l.rectifica.facturaId}`} className="mono">{f.rectificacion!.facturas.find((r) => r.facturaId === l.rectifica!.facturaId)?.numero}</Enlace></span>}
                    {x?.documento && <span className="dato-menor">{ruta ? <Enlace a={ruta} className="mono">{x.documento}</Enlace> : <span className="mono">{x.documento}</span>}</span>}
                    {!!l.liquida?.length && <span className="dato-menor"><DocumentosPagados conceptos={l.liquida} /></span>}
                    {!!l.imputa?.albaranes.length && <Imputada imputacion={l.imputa} />}
                    {contable && <span className="dato-menor">{contable}</span>}
                  </div>
                </td>
                <td data-titulo="Cantidad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                <td data-titulo="Precio" className="num">{unitario(l.precioUnitario, DECIMALES_PRECIO)}</td>
                <td data-titulo="Dto. %" className="num">{textoDescuento(l.descuento, l.descuento2)}</td>
                <td data-titulo="Impuesto">{l.suplido ? "Suplido" : etiquetaCorta({ codigo: l.codigoIva, porcentaje: seAutoliquida(l.operacion) ? 0 : l.porcentajeIva })}</td>
                <td data-titulo="Base" className="num">{dinero(l.importe)}</td>
              </tr>
            );
          })}
        </tbody>
      </table>
    </div>
  );
}
