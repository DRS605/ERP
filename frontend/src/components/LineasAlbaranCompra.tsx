import { useMemo, useState, type Dispatch, type ReactNode, type SetStateAction } from "react";
import {
  conLeidoEnAlbaran, conPropuestaDeAlbaran, entraEnLotes, factorDeLinea, filasDeLotes, lineaDeArticulo, lotesEscritos, type AlbaranCompra, type ArticuloDe, type LineaAlbaranCompra, type LineaAlbaranForm, type PedidoPorRecibir,
} from "../lib/albaranesCompra";
import { useCargosGuardados, type CargoDeLinea } from "../lib/cargosVenta";
import { conceptoCompraNuevo, type ConceptoCompra, type ControlConceptosCompra } from "../lib/conceptosCompra";
import { cantidad } from "../lib/format";
import { etiquetaCorta, impuestosDeCompra, nombreImpuesto } from "../lib/impuestos";
import { loteVacio, reglasDe, type FilaLote } from "../lib/lotes";
import { useDinero, useMonedaEnUso } from "../lib/moneda";
import type { Almacen } from "../lib/movimientosStock";
import { nombreDePais, PAISES } from "../lib/paises";
import {
  conUnidad, DECIMALES_PRECIO, importeEscrito, ivaDeLineaCompra, leerDescuento, precioTexto, textoDescuento, totalesDeCompra, usePropuestaCompra, type ProductoCompra, type ReglaIvaCompra, type TotalesPedido,
} from "../lib/pedidosCompra";
import { redondear } from "../lib/redondeo";
import { cantidadCon, useUnidades, type UnidadMedida } from "../lib/unidades";
import { ArticulosHabituales } from "./ArticulosHabituales";
import { BuscadorArticulo } from "./BuscadorArticulo";
import { CargosDocumento, ConceptosDeLinea, FilasConceptos, NotaCargos, puestosEnLinea, ResumenCargos } from "./CargosDocumento";
import { EditorLotes } from "./EditorLotes";
import { Enlace } from "./Enlace";
import { Campo } from "./Ficha";
import { LectorCodigos } from "./LectorCodigos";
import { MalDescuento, PrecioDeLinea, TotalesCompra, UnidadDeLinea, useNotasDePrecio } from "./LineasCompra";

interface Props {
  lineas: LineaAlbaranForm[];
  onCambio: Dispatch<SetStateAction<LineaAlbaranForm[]>>;
  articuloDe: ArticuloDe;
  proveedorId: string;
  /** El día en que entra: el de los precios y desde el que se cuenta la vida útil. */
  fecha: string;
  almacenes: Almacen[];
  iva: ReglaIvaCompra;
  conRecargo: boolean;
  conceptos: ControlConceptosCompra;
  /** Los pedidos del proveedor con algo por recibir: lo que se lee con el lector entra en ellos. */
  pedidos?: PedidoPorRecibir[];
  /** Abre lo que falta por recibir de sus pedidos. */
  onRecuperar?: () => void;
  /** El guardado, si ya tiene algo en una factura: solo cambian los precios de lo que falta por facturar. */
  facturado?: AlbaranCompra;
}

/** Las líneas de un albarán de compra que se está haciendo o cambiando. Las de un pedido traen su artículo, su unidad y su precio; las demás, lo que propone el proveedor. */
export function LineasAlbaranCompra({ lineas, onCambio, articuloDe, proveedorId, fecha: dia, almacenes, iva, conRecargo, conceptos, pedidos = [], onRecuperar, facturado }: Props) {
  const moneda = useMonedaEnUso();
  const unidades = useUnidades() ?? [];
  const [busquedas, setBusquedas] = useState(0);
  const [ultima, setUltima] = useState("");
  const [habituales, setHabituales] = useState(false);
  const deCompra = useMemo(() => impuestosDeCompra(iva.impuestos), [iva.impuestos]);
  const codigos = lineas.map((l) => ivaDeLineaCompra(l, articuloDe(l), iva));
  const totales = conceptos.previstos?.totales ?? totalesDeCompra(lineas.map((l, i) => ({ codigoIva: codigos[i], importe: importeEscrito(l) })), iva.impuestos, conRecargo);
  const guardados = useCargosGuardados(moneda, !facturado, "/compras/conceptos/guardados");
  const nuevo = (deLinea?: string) => conceptoCompraNuevo(true, deLinea);
  const paraEscribir = { control: conceptos, compra: { nuevo }, impuestos: iva.impuestos, guardados, lineas };
  const enSuMoneda = (a: ProductoCompra): ProductoCompra => (moneda.aplicado === 1 ? a : { ...a, precioCompra: moneda.aplicado ? (a.precioCompra ?? 0) * moneda.aplicado : undefined });
  function anadir(nueva: LineaAlbaranForm) {
    onCambio((antes) => [...antes, nueva]);
    setUltima(nueva.clave);
    setBusquedas((n) => n + 1);
  }
  const columnas = 7;
  const tipoDe = (codigo: string | null | undefined) => {
    const suyo = iva.impuestos.find((x) => x.codigo === codigo);
    return suyo ? etiquetaCorta(suyo) : codigo ?? "";
  };
  return (
    <>
      {!facturado && (
        <>
          <div className="rejilla anadir-lineas">
            <Campo etiqueta="Añadir un artículo" id="la_articulo" ancho={3}><BuscadorArticulo key={busquedas} id="la_articulo" uso="Compra" onElegir={(a) => anadir(lineaDeArticulo(enSuMoneda(a)))} /></Campo>
            <div className="campo ancho-3">
              <LectorCodigos uso="Compra" onLeido={(l) => { onCambio((antes) => conLeidoEnAlbaran(antes, { ...l, producto: { ...l.producto, precioCompra: enSuMoneda(l.producto).precioCompra ?? 0 } }, pedidos)); }} />
            </div>
          </div>
          <div className="botones-lineas">
            {onRecuperar && <button type="button" className="btn small secondary" onClick={onRecuperar}>Recuperar de pedidos</button>}
            {proveedorId && <button type="button" className="btn small secondary" onClick={() => setHabituales(true)}>Artículos habituales</button>}
            <button type="button" className="btn small terciario" onClick={() => anadir(lineaDeArticulo())}>Línea sin artículo</button>
          </div>
        </>
      )}
      {lineas.length === 0 ? <p className="vacio-ficha">Sin líneas.</p> : (
        <>
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-lineas lineas-albaran lineas-compra" aria-label="Líneas">
              <thead>
                <tr>
                  <th>Artículo</th><th className="num">Cantidad</th><th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(codigos)}</th><th className="num">Base</th>
                  <th aria-label="Acciones" />
                </tr>
              </thead>
              {lineas.map((l, i) => (
                <Linea key={l.clave} linea={l} n={i + 1} articulo={articuloDe(l)} columnas={columnas} nueva={l.clave === ultima} unidades={unidades} proveedorId={proveedorId} dia={dia} almacenes={almacenes}
                  codigoIva={codigos[i]} impuestos={deCompra} calculada={conceptos.linea(i)} soloPrecio={!!facturado}
                  conceptos={facturado
                    ? <FilasConceptos columnas={columnas} detras={1} conceptos={l.guardada ? puestosEnLinea(facturado.conceptos, l.guardada.id, tipoDe, true) : []} />
                    : <ConceptosDeLinea {...paraEscribir} columnas={columnas} linea={{ clave: l.clave, nombre: l.descripcion.trim() || `la línea ${i + 1}`, codigoIva: codigos[i] }} />}
                  onConcepto={() => conceptos.cambiar((antes) => [...antes, nuevo(l.clave)])}
                  onCambio={(como) => onCambio((antes) => antes.map((x) => (x.clave === l.clave ? como(x) : x)))} onQuitar={() => onCambio((antes) => antes.filter((x) => x.clave !== l.clave))} />
              ))}
            </table>
          </div>
          {facturado ? <ResumenCargos cargos={facturado.conceptos} compra /> : <CargosDocumento {...paraEscribir} />}
          <TotalesCompra totales={totales} conceptos={conceptos.previstos?.cargos} neto={conceptos.previstos?.netoLineas} alDia={conceptos.alDia} />
        </>
      )}
      {habituales && (
        <ArticulosHabituales documento="albarán" proveedorId={proveedorId} puestos={lineas.map((l) => l.productoId)} onCerrar={() => setHabituales(false)}
          onAnadir={(suyos) => {
            onCambio((antes) => [...antes, ...suyos.map((s): LineaAlbaranForm => ({ ...lineaDeArticulo(), productoId: s.productoId, descripcion: s.descripcion, cantidad: s.cantidad, unidad: s.unidad ?? "", aMano: { unidad: !!s.unidad } }))]);
            setHabituales(false);
          }} />
      )}
    </>
  );
}

function Linea({ linea: l, n, articulo, columnas, nueva, unidades, proveedorId, dia, almacenes, codigoIva, impuestos, calculada, soloPrecio, conceptos, onConcepto, onCambio, onQuitar }: {
  linea: LineaAlbaranForm; n: number; articulo: ProductoCompra | undefined; columnas: number; nueva: boolean; unidades: UnidadMedida[]; proveedorId: string; dia: string; almacenes: Almacen[];
  codigoIva: string; impuestos: ReglaIvaCompra["impuestos"]; calculada: { precioUnitario: number | null; base: number; coste: number; cargos: CargoDeLinea[] } | undefined;
  /** Ya hay algo facturado: la mercancía no cambia. */
  soloPrecio: boolean;
  conceptos: ReactNode; onConcepto: () => void; onCambio: (cambio: (l: LineaAlbaranForm) => LineaAlbaranForm) => void; onQuitar: () => void;
}) {
  const { divisa, aplicado } = useMonedaEnUso();
  const { dinero, unitario } = useDinero();
  const g = l.guardada;
  const [masDatos, setMasDatos] = useState(false);
  const dePedido = !!l.dePedido || !!g?.lineaPedidoId;
  const facturada = (g?.cantidadFacturada ?? 0) > 0;
  const entra = Number(l.cantidad) || 0;
  const comoEstaba = g !== undefined && entra === g.cantidad && l.unidad === (g.unidad ?? "");
  const enOtra = aplicado !== 1;
  // El precio de lo que se pidió es el del pedido; el de lo demás, el que tenga el proveedor.
  usePropuestaCompra(!l.productoId || dePedido || soloPrecio || comoEstaba || (enOtra && aplicado === null) ? null : {
    productoId: l.productoId, proveedorId, cantidad: entra, unidad: l.aMano.unidad ? l.unidad : null, fecha: dia, ...(enOtra && { divisa, cambio: aplicado }),
  }, (p) => onCambio((x) => conPropuestaDeAlbaran(x, p)), () => onCambio((x) => ({ ...x, leyendo: true })));
  const poner = (campos: Partial<LineaAlbaranForm>, aMano?: LineaAlbaranForm["aMano"]) => onCambio((x) => ({ ...x, ...campos, aMano: { ...x.aMano, ...aMano } }));
  const nombre = l.descripcion.trim() || `la línea ${n}`;

  const reglas = l.reglas ?? reglasDe(articulo);
  const factor = factorDeLinea(l, articulo);
  // Los que ya tenía, mientras no se toquen.
  const suyos = useMemo<FilaLote[]>(() => (g ? filasDeLotes(g, reglas) : [loteVacio()]), [g, reglas.trazabilidad]); // eslint-disable-line react-hooks/exhaustive-deps
  const conLotes = !!l.productoId && entra > 0 && !soloPrecio && (reglas.trazabilidad !== "Ninguna" || masDatos || !!l.lotes?.length || !!g?.lotes.length);
  const conAlmacen = !soloPrecio && almacenes.length > 1 && (masDatos || !!l.almacenId);
  const conOrigen = !soloPrecio && (masDatos || !!l.paisOrigen);
  const puedeMas = !soloPrecio && !masDatos && (!conOrigen || (!!l.productoId && !conLotes && entra > 0) || (almacenes.length > 1 && !conAlmacen));

  const pendiente = l.dePedido?.pendiente ?? (g?.lineaPedidoId ? (g.pendientePedido ?? 0) + g.cantidad : null);
  const numeroPedido = l.dePedido?.numero ?? g?.pedidoNumero;
  const pedidoId = l.dePedido?.pedidoId ?? g?.pedidoId;
  const deSuPedido = l.dePedido ? { precio: l.dePedido.precio, descuento: l.dePedido.descuento } : g?.precioPedido != null ? { precio: g.precioPedido, descuento: null } : null;
  const otroPrecio = deSuPedido && l.precioUnitario !== "" && (Number(l.precioUnitario) !== Number(precioTexto(deSuPedido.precio)) || (deSuPedido.descuento !== null && l.descuento.trim() !== deSuPedido.descuento));
  const dePrecio = useNotasDePrecio(l, proveedorId !== "", onCambio);
  const notas = [
    leerDescuento(l.descuento) === null && <MalDescuento key="dto" />,
    pendiente !== null && entra > pendiente && <span key="mas" className="mal">Supera lo pendiente del pedido en {cantidadCon(redondear(entra - pendiente, 4), l.unidad)}.</span>,
    facturada && <span key="facturada">Facturado: {cantidadCon(g!.cantidadFacturada, l.unidad)}.</span>,
    !!g?.cantidadDevuelta && <span key="devuelta">Devuelto: {cantidadCon(g.cantidadDevuelta, l.unidad)}.</span>,
    otroPrecio && !facturada && (
      <span key="pedido">
        Precio del pedido: {unitario(deSuPedido.precio, DECIMALES_PRECIO)}{deSuPedido.descuento && ` −${deSuPedido.descuento} %`}.{" "}
        <button type="button" className="enlace" onClick={() => poner({ precioUnitario: precioTexto(deSuPedido.precio), ...(deSuPedido.descuento !== null && { descuento: deSuPedido.descuento }) }, { precio: true })}>Usarlo</button>
      </span>
    ),
    ...(dePedido || soloPrecio ? [] : dePrecio),
    l.precioUnitario === "" && !l.leyendo && <span key="sinprecio" className="mal">Sin precio.</span>,
    articulo && factor !== 1 && entra > 0 && <span key="base">{cantidadCon(entra, l.unidad)} = {cantidadCon(redondear(entra * factor, 3), articulo.unidad)}</span>,
  ].filter(Boolean);
  const incluidos = calculada?.cargos ?? (soloPrecio ? g?.conceptos : undefined) ?? [];

  return (
    <tbody>
      <tr>
        <td data-titulo="Artículo">
          <div className="articulo-linea">
            {soloPrecio ? <strong>{l.descripcion}</strong> : <input aria-label={`Descripción de la línea ${n}`} maxLength={300} autoFocus={nueva && !l.productoId} value={l.descripcion} onChange={(e) => poner({ descripcion: e.target.value })} />}
            <span className="sus-referencias">
              {articulo && <Enlace a={`/productos/${articulo.id}`} className="mono">{articulo.referencia}</Enlace>}
              {soloPrecio ? l.referencia && <span className="mono">{l.referencia}</span>
                : <input aria-label={`Referencia del proveedor de ${nombre}`} placeholder="Ref. proveedor" maxLength={60} value={l.referencia} onChange={(e) => poner({ referencia: e.target.value }, { referencia: true })} />}
              {numeroPedido && pedidoId && <Enlace a={`/pedidos-compra/${pedidoId}`} className="mono entero">{numeroPedido}</Enlace>}
              {puedeMas && <button type="button" className="enlace" aria-label={`Más datos de ${nombre}`} onClick={() => setMasDatos(true)}>Más datos</button>}
            </span>
          </div>
        </td>
        <td data-titulo="Cantidad" className="num">
          <span className="cantidad-unidad">
            {soloPrecio ? cantidad(entra) : (
              <input className="num" type="number" step="any" min={0} aria-label={`Cantidad de ${nombre}`} autoFocus={nueva && !!l.productoId} value={l.cantidad} onChange={(e) => poner({ cantidad: e.target.value })}
                onKeyDown={(e) => {
                  if (e.key !== "Enter") return;
                  e.preventDefault();
                  document.getElementById("la_articulo")?.focus();
                }} />
            )}
            <UnidadDeLinea linea={l} nombre={nombre} articulo={articulo} fija={dePedido || soloPrecio} unidades={unidades} onCambio={(u) => onCambio((x) => conUnidad(x, u, articulo))} />
          </span>
          {pendiente !== null && <span className="dato-menor">Pendiente {cantidad(pendiente)}</span>}
        </td>
        <PrecioDeLinea linea={l} nombre={nombre} fijo={facturada} codigoIva={codigoIva} impuestos={impuestos} poner={poner} />
        <td data-titulo="Base" className="num">{dinero(calculada?.base ?? importeEscrito(l))}</td>
        <td className="acciones-fila">
          {!soloPrecio && (
            <>
              <button type="button" className="btn small ghost" aria-label={`Añadir concepto a ${nombre}`} onClick={onConcepto}>+ Concepto</button>
              <button type="button" className="btn small ghost" onClick={onQuitar} aria-label={`Quitar ${nombre}`}>Quitar</button>
            </>
          )}
        </td>
      </tr>
      {(conAlmacen || conOrigen) && (
        <tr className="notas-linea">
          <td colSpan={columnas}>
            <div className="mas-de-linea">
              {conAlmacen && (
                <label>Almacén
                  <select aria-label={`Almacén de ${nombre}`} value={l.almacenId ?? ""} onChange={(e) => poner({ almacenId: e.target.value })}>
                    <option value="">Según albarán</option>
                    {l.almacenId && !almacenes.some((a) => a.id === l.almacenId) && <option value={l.almacenId}>{g?.almacenNombre ?? "Almacén"}</option>}
                    {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
                  </select>
                </label>
              )}
              {conOrigen && (
                <label>País de origen
                  <select aria-label={`País de origen de ${nombre}`} value={l.paisOrigen ?? ""} onChange={(e) => poner({ paisOrigen: e.target.value })}>
                    <option value="">Según artículo</option>
                    {PAISES.map((p) => <option key={p.codigo} value={p.codigo}>{p.nombre}</option>)}
                  </select>
                </label>
              )}
            </div>
          </td>
        </tr>
      )}
      {conLotes && (
        <tr className="fila-lotes">
          <td colSpan={columnas}><EditorLotes id={`la_${l.clave}`} filas={l.lotes ?? suyos} onCambio={(lotes) => poner({ lotes })} reglas={reglas} entra={entraEnLotes(l, reglas, factor)} dia={dia} articulo={nombre} deProveedor /></td>
        </tr>
      )}
      {(notas.length > 0 || incluidos.length > 0) && (
        <tr className="notas-linea"><td colSpan={columnas}>{notas}{incluidos.length > 0 && <NotaCargos precio={calculada?.precioUnitario ?? null} cargos={incluidos} costeDeEntrada={calculada?.coste ?? g?.costeUnitario} />}</td></tr>
      )}
      {conceptos}
    </tbody>
  );
}

/** Las líneas y los totales de un albarán que no se está cambiando. */
export function AlbaranCompraLeido({ albaran: a }: { albaran: AlbaranCompra }) {
  return (
    <>
      <LineasLeidasDeAlbaran lineas={a.lineas} conceptos={a.conceptos} totales={a.totales} />
      <ResumenCargos cargos={a.conceptos} compra />
      <TotalesCompra totales={a.totales} conceptos={a.conceptos} neto={a.netoLineas} />
    </>
  );
}

function LineasLeidasDeAlbaran({ lineas, conceptos, totales }: { lineas: LineaAlbaranCompra[]; conceptos?: ConceptoCompra[] | null; totales?: TotalesPedido | null }) {
  const { dinero, unitario } = useDinero();
  const enParte = lineas.some((l) => l.cantidadFacturada > 0 && l.pendienteFacturar > 0) || (lineas.some((l) => l.cantidadFacturada > 0) && lineas.some((l) => l.pendienteFacturar > 0));
  const tipoDe = (codigo: string | null | undefined) => {
    const d = totales?.desglose.find((x) => x.codigoIva === codigo);
    return d ? etiquetaCorta(d.porcentaje || !/^IVA/i.test(d.codigoIva) ? { codigo: d.codigoIva, porcentaje: d.porcentaje } : { codigo: d.codigoIva, nombre: d.nombre, porcentaje: 0 }) : codigo ?? "";
  };
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-lineas" aria-label="Líneas">
        <thead>
          <tr>
            <th>Artículo</th><th className="num">Cantidad</th>{enParte && <th className="num">Facturado</th>}<th className="num">Precio</th><th className="num">Dto. %</th><th>{nombreImpuesto(lineas.map((l) => l.codigoIva))}</th><th className="num">Base</th>
          </tr>
        </thead>
        {lineas.map((l) => (
          <tbody key={l.id}>
            <tr>
              <td data-titulo="Artículo">
                <div>
                  {l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}
                  {l.referenciaProveedor && <span className="dato-menor">Ref. proveedor <span className="mono">{l.referenciaProveedor}</span></span>}
                  {l.pedidoNumero && l.pedidoId && <span className="dato-menor">Pedido <Enlace a={`/pedidos-compra/${l.pedidoId}`} className="mono">{l.pedidoNumero}</Enlace></span>}
                  {l.lotes.length > 0 && <span className="dato-menor">Lote <span className="mono">{lotesEscritos(l.lotes)}</span></span>}
                  {l.almacenNombre && <span className="dato-menor">{l.almacenNombre}</span>}
                  {l.paisOrigen && <span className="dato-menor">Origen: {nombreDePais(l.paisOrigen)}</span>}
                  {!!l.cantidadDevuelta && <span className="dato-menor">Devuelto: {cantidadCon(l.cantidadDevuelta, l.unidad)}</span>}
                  {!!l.conceptos?.length && <NotaCargos cargos={l.conceptos} costeDeEntrada={l.costeUnitario} />}
                </div>
              </td>
              <td data-titulo="Cantidad" className="num" title={l.unidad && l.factorUnidad !== 1 ? `${l.unidad} de ${cantidad(l.factorUnidad)}` : undefined}>{cantidadCon(l.cantidad, l.unidad)}</td>
              {enParte && <td data-titulo="Facturado" className="num">{l.cantidadFacturada ? cantidad(l.cantidadFacturada) : ""}</td>}
              <td data-titulo="Precio" className="num">{l.sinPrecio ? <span className="mal">Sin precio</span> : unitario(l.precioUnitario, DECIMALES_PRECIO)}</td>
              <td data-titulo="Dto. %" className="num">{textoDescuento(l.descuento, l.descuento2)}</td>
              <td data-titulo="Impuesto">{tipoDe(l.codigoIva)}</td>
              <td data-titulo="Base" className="num">{l.sinPrecio ? "" : dinero(l.importe)}</td>
            </tr>
            <FilasConceptos columnas={6 + Number(enParte)} conceptos={puestosEnLinea(conceptos, l.id, tipoDe, true)} />
          </tbody>
        ))}
      </table>
    </div>
  );
}
