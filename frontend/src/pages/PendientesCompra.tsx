import { useEffect, useMemo, useState } from "react";
import { BuscadorProveedor } from "../components/BuscadorProveedor";
import { useMaestrosCompra } from "../components/CabeceraCompra";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { SelectorMaestro } from "../components/Ficha";
import { CabeceraPendientes, dias, EstadoUnoAUno, Menor, TablaPendientes, usePendientes, useUnoAUno, type ColumnaPendiente, type DocumentoElegible } from "../components/InformePendientes";
import { api } from "../lib/cliente";
import {
  CLASES_COMPRA, claseDeCompra, filtrosDeCompra, filtrosParaCompra, rutaInformeCompra, SITUACIONES_COMPRA,
  type AlbaranPorFacturar, type ClaseCompra, type CotejoDeAlbaranes, type DevolucionSinCompensar, type FiltrosCompra, type LineaPorRecibir,
} from "../lib/comprasPendientes";
import { nombreCausa } from "../lib/devolucionesCompra";
import { consultaDe } from "../lib/documentosAlmacen";
import { MAXIMO_ELEGIDOS } from "../lib/documentosPendientes";
import { cantidad, eur, fecha } from "../lib/format";
import { useAnotarConsulta, useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Proveedor } from "../lib/tipos";
import { cantidadCon } from "../lib/unidades";

type Fila = LineaPorRecibir | AlbaranPorFacturar | DevolucionSinCompensar;

const Situacion = ({ valor }: { valor: string }) => <span className={`pill ${SITUACIONES_COMPRA[valor]?.clase ?? ""}`.trim()}>{SITUACIONES_COMPRA[valor]?.nombre ?? valor}</span>;
const DeProveedor = ({ id, nombre }: { id: string | null; nombre: string }) => (id ? <Enlace a={`/proveedores/${id}`}>{nombre}</Enlace> : <>{nombre}</>);

function columnasPedidos(porArticulo: boolean): ColumnaPendiente<LineaPorRecibir>[] {
  return [
    {
      titulo: "Prevista",
      celda: (l) => (
        <>{l.fechaPrevista ? fecha(l.fechaPrevista) : "Sin fecha"}{l.diasDeRetraso > 0 && <Menor><span className="mal">{dias(l.diasDeRetraso)} de retraso</span></Menor>}{l.reclamado && <Menor>Reclamado: {fecha(l.reclamado)}</Menor>}</>
      ),
    },
    { titulo: "Pedido", celda: (l) => <><Enlace a={`/pedidos-compra/${l.pedidoId}`} className="mono entero">{l.pedido}</Enlace>{l.referencia && <Menor>{l.referencia}</Menor>}{!l.enviado && <Menor><span className="pill warn">Sin enviar</span></Menor>}</> },
    { titulo: "Proveedor", texto: true, celda: (l) => <><DeProveedor id={l.proveedorId} nombre={l.proveedor} />{l.comprador && <Menor>{l.comprador}</Menor>}</> },
    {
      titulo: "Artículo", texto: true,
      celda: (l) => <>{l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}{(l.codigo || l.referenciaProveedor) && <Menor><span className="mono">{[l.codigo, l.referenciaProveedor].filter(Boolean).join(" · ")}</span></Menor>}</>,
    },
    {
      titulo: "Pendiente", num: true,
      celda: (l) => (
        <>
          {cantidadCon(l.pendiente, l.unidad)}
          {l.recibida > 0 && <Menor>Recibida: {cantidad(l.recibida)} de {cantidad(l.pedida)}</Menor>}
          {l.facturada > l.recibida && <Menor><span className="mal">Facturada: {cantidad(l.facturada)}</span></Menor>}
        </>
      ),
      total: (t) => (porArticulo && t.cantidad !== null ? cantidad(t.cantidad) : ""),
    },
    { titulo: "Kg netos", num: true, celda: (l) => l.kilos !== null && cantidad(l.kilos), total: (t) => (t.kilos !== null ? cantidad(t.kilos) : "") },
    { titulo: "Importe", num: true, celda: (l) => eur(l.importe), total: (t) => eur(t.importe) },
  ];
}

function columnasAlbaranes(): ColumnaPendiente<AlbaranPorFacturar>[] {
  return [
    { titulo: "Albarán", celda: (a) => <><Enlace a={`/albaranes-compra/${a.id}`} className="mono entero">{a.numero}</Enlace>{a.referencia && <Menor>{a.referencia}</Menor>}</> },
    { titulo: "Fecha", celda: (a) => <>{fecha(a.fecha)}<Menor>{a.dias === 0 ? "Hoy" : `Hace ${dias(a.dias)}`}</Menor></> },
    { titulo: "Proveedor", texto: true, celda: (a) => <DeProveedor id={a.proveedorId} nombre={a.proveedor} /> },
    { titulo: "Pedido", celda: (a) => <DocumentosEnlazados documentos={a.pedidos.map((p) => ({ id: p.id, numero: p.numeroCompleto }))} base="/pedidos-compra" /> },
    {
      titulo: "Situación",
      celda: (a) => (
        <>
          <Situacion valor={a.situacion} />{" "}{a.situacion === "FueraDePlazo" && a.sinPrecio > 0 && <Situacion valor="SinPrecio" />}{a.estado === "FacturadoParcial" && <span className="pill">Facturado en parte</span>}
          {a.contabilizado === false && <Situacion valor="SinContabilizar" />}
        </>
      ),
    },
    { titulo: "Plazo", celda: (a) => <span className={a.situacion === "FueraDePlazo" ? "mal" : undefined}>{fecha(a.plazo)}</span> },
    { titulo: "Pendiente", num: true, celda: (a) => <>{eur(a.importe)}{a.importe !== a.base && <Menor>de {eur(a.base)}</Menor>}</>, total: (t) => eur(t.importe) },
  ];
}

function columnasDevoluciones(): ColumnaPendiente<DevolucionSinCompensar>[] {
  return [
    { titulo: "Devolución", celda: (d) => <><Enlace a={`/devoluciones-compra/${d.id}`} className="mono entero">{d.numero}</Enlace>{d.autorizacion && <Menor>Autorización: {d.autorizacion}</Menor>}</> },
    { titulo: "Salida", celda: (d) => <>{d.fechaSalida ? fecha(d.fechaSalida) : "Pendiente"}<Menor>{d.dias === 0 ? "Hoy" : `Hace ${dias(d.dias)}`}</Menor></> },
    { titulo: "Proveedor", texto: true, celda: (d) => <DeProveedor id={d.proveedorId} nombre={d.proveedor} /> },
    { titulo: "Artículos", texto: true, celda: (d) => <>{d.articulos}{d.albaranes.length > 0 && <Menor><DocumentosEnlazados documentos={d.albaranes.map((a) => ({ id: a.id, numero: a.numeroCompleto }))} base="/albaranes-compra" /></Menor>}</> },
    { titulo: "Causa", texto: true, celda: (d) => nombreCausa(d.causa) },
    { titulo: "Situación", celda: (d) => <Situacion valor={d.situacion} /> },
    { titulo: "Pendiente", num: true, celda: (d) => <>{eur(d.importe)}{d.importe !== d.total && <Menor>de {eur(d.total)}</Menor>}</>, total: (t) => eur(t.importe) },
  ];
}

const elegidoDe = (clase: ClaseCompra, x: Fila): DocumentoElegible => {
  if (clase === "pedidos") {
    const l = x as LineaPorRecibir;
    return { id: l.pedidoId, numeroCompleto: l.pedido, clienteNombre: l.proveedor, importe: l.importe, situacion: "", terceroId: l.proveedorId };
  }
  const d = x as AlbaranPorFacturar | DevolucionSinCompensar;
  return { id: d.id, numeroCompleto: d.numero, clienteNombre: d.proveedor, importe: d.importe, situacion: d.situacion, terceroId: d.proveedorId };
};

/** Documentos de compra pendientes: pedidos por recibir con su fecha prevista, albaranes por facturar con el cotejo de su cuenta y devoluciones por compensar. */
export function PendientesCompra() {
  const inicial = useConsulta();
  const ir = useIr();
  const [clase, setClase] = useState<ClaseCompra>(() => claseDeCompra(inicial.get("ver")));
  const [f, setF] = useState<FiltrosCompra>(() => filtrosDeCompra(inicial));
  const [proveedor, setProveedor] = useState("");
  const [cotejo, setCotejo] = useState<CotejoDeAlbaranes | null>(null);
  const maestros = useMaestrosCompra(true);
  useAnotarConsulta(consultaDe({ ver: clase, ...f }));
  const p = usePendientes<Fila>({
    clase, ruta: (formato, resumen) => rutaInformeCompra(clase, f, formato, resumen), fichero: `${clase}-compra-pendientes`, escribiendo: !!f.texto, documentoDe: (x) => elegidoDe(clase, x),
  });
  // Con el proveedor en la dirección falta su nombre.
  useEffect(() => {
    if (f.proveedor && !proveedor) api.get<Proveedor>(`/proveedores/${f.proveedor}`).then((x) => setProveedor(x?.nombre ?? "")).catch(() => undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [f.proveedor]);
  useEffect(() => {
    if (clase !== "albaranes") return;
    let vigente = true;
    api.get<CotejoDeAlbaranes | null>("/informes/compras-pendientes/cotejo").then((x) => { if (vigente) setCotejo(x ?? null); }).catch(() => undefined);
    return () => { vigente = false; };
  }, [clase]);

  const c = CLASES_COMPRA[clase];
  const columnas = useMemo(
    () => (clase === "pedidos" ? columnasPedidos(p.informe?.agrupacion === "Articulo") : clase === "albaranes" ? columnasAlbaranes() : columnasDevoluciones()) as ColumnaPendiente<Fila>[],
    [clase, p.informe?.agrupacion],
  );
  const poner = (cambio: Partial<FiltrosCompra>) => { setF((antes) => ({ ...antes, ...cambio })); p.limpiar(); };
  const cambiarClase = (otra: ClaseCompra) => { setClase(otra); setF(filtrosParaCompra(otra, f)); p.limpiar(); p.presentar(null); };
  const conFiltros = Object.entries(f).some(([clave, valor]) => valor && clave !== "agrupar");

  return (
    <div className="documentos-pendientes">
      <CabeceraPendientes titulo="Documentos de compra pendientes" clases={CLASES_COMPRA} clase={clase} onClase={cambiarClase} texto={f.texto} onTexto={(texto) => poner({ texto })} pendientes={p} />

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros">
        <div className="rejilla-filtros">
          <div className="campo">
            <label htmlFor="pc_proveedor">Proveedor</label>
            {f.proveedor
              ? <div className="elegido"><span>{proveedor}</span> <button type="button" className="btn small terciario" onClick={() => { setProveedor(""); poner({ proveedor: "" }); }}>Todos</button></div>
              : <BuscadorProveedor id="pc_proveedor" onElegir={(x) => { setProveedor(x.nombre); poner({ proveedor: x.id }); }} />}
          </div>
          <div className="campo"><label htmlFor="pc_desde">{c.fechas[0]}</label><input id="pc_desde" type="date" value={f.desde} onChange={(e) => poner({ desde: e.target.value })} /></div>
          <div className="campo"><label htmlFor="pc_hasta">{c.fechas[1]}</label><input id="pc_hasta" type="date" value={f.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></div>
          {clase === "pedidos" && maestros.compradores.length > 1 && (
            <div className="campo"><label htmlFor="pc_comprador">Comprador</label><SelectorMaestro id="pc_comprador" valor={f.comprador} opciones={maestros.compradores} onCambio={(v) => poner({ comprador: v })} vacioTexto="Todos" /></div>
          )}
          {c.conAlmacen && maestros.almacenes.length > 1 && (
            <div className="campo"><label htmlFor="pc_almacen">Almacén</label><SelectorMaestro id="pc_almacen" valor={f.almacen} opciones={maestros.almacenes} onCambio={(v) => poner({ almacen: v })} vacioTexto="Todos" /></div>
          )}
          <div className="campo">
            <label htmlFor="pc_agrupar">Agrupar por</label>
            <select id="pc_agrupar" value={f.agrupar || c.habitual} onChange={(e) => poner({ agrupar: e.target.value === c.habitual ? "" : e.target.value })}>{c.agrupar.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}</select>
          </div>
        </div>
      </section>

      <TablaPendientes
        pendientes={p} datos={c} columnas={columnas} situaciones={SITUACIONES_COMPRA} situacion={f.situacion} onSituacion={(situacion) => poner({ situacion })} conFiltros={conFiltros}
        claveDe={(x, i) => (clase === "pedidos" ? (x as LineaPorRecibir).lineaId : `${elegidoDe(clase, x).id}|${i}`)}
      >
        {clase === "albaranes" && cotejo && <Cotejo datos={cotejo} />}
        {p.marcados.length > 0 && <Acciones clase={clase} documentos={p.marcados} ir={ir} onHecho={p.recargar} onQuitar={p.limpiar} />}
      </TablaPendientes>
    </div>
  );
}

/** El saldo de la cuenta de facturas pendientes de recibir frente a los albaranes. */
function Cotejo({ datos: c }: { datos: CotejoDeAlbaranes }) {
  return (
    <section className="tarjeta-lista tarjeta-seccion" aria-label={`Cotejo con la cuenta ${c.cuenta}`}>
      <div className="cabecera-tarjeta"><h2>Cotejo con la cuenta {c.cuenta}</h2></div>
      <table className="tabla-ficha tabla-cotejo">
        <tbody>
          <tr><td>Saldo de la cuenta</td><td className="num">{eur(c.saldo)}</td></tr>
          <tr><td>Albaranes por facturar contabilizados</td><td className="num">{eur(c.albaranes)}</td></tr>
          {c.porRegularizar !== 0 && <tr><td>Facturas registradas sin contabilizar</td><td className="num">{eur(c.porRegularizar)}</td></tr>}
          <tr className="fila-total"><td>Diferencia</td><td className="num">{c.diferencia === 0 ? eur(0) : <span className="mal">{eur(c.diferencia)}</span>}</td></tr>
          {c.sinContabilizar > 0 && <tr><td>Albaranes sin contabilizar · {c.sinContabilizar}</td><td className="num">{eur(c.importeSinContabilizar)}</td></tr>}
        </tbody>
      </table>
    </section>
  );
}

const JUNTOS = { pedidos: "pedidoCompra", albaranes: "albaranCompra", devoluciones: "devolucionCompra" } as const;

/** Lo que se hace con los documentos seleccionados. */
function Acciones({ clase, documentos, ir, onHecho, onQuitar }: { clase: ClaseCompra; documentos: DocumentoElegible[]; ir?: (ruta: string) => void; onHecho: () => void; onQuitar: () => void }) {
  const { haciendo, fallos, hacer } = useUnoAUno(onHecho);
  const compra = sesion.tienePermiso("compra.gestionar");
  const factura = sesion.tienePermiso("gasto.gestionar");
  // Un albarán o una factura son de un solo proveedor.
  const deUno = !!documentos[0].terceroId && documentos.every((d) => d.terceroId === documentos[0].terceroId);
  const abonables = clase === "devoluciones" && documentos.every((d) => d.situacion === "PorAbonar");
  const demasiados = documentos.length > MAXIMO_ELEGIDOS;
  const ids = documentos.map((d) => d.id).join(",");
  const femenino = clase === "devoluciones";
  return (
    <div className="barra-elegidos" role="toolbar" aria-label={`Acciones con ${femenino ? "las devoluciones seleccionadas" : `los ${CLASES_COMPRA[clase].varios} seleccionados`}`}>
      <strong>{documentos.length} {femenino ? "seleccionada" : "seleccionado"}{documentos.length === 1 ? "" : "s"} · {eur(documentos.reduce((t, d) => t + d.importe, 0))}</strong>
      {clase === "pedidos" && compra && ir && deUno && <button type="button" className="btn small" disabled={demasiados} onClick={() => ir(`/albaranes-compra/nuevo?pedidos=${ids}`)}>Registrar recepción</button>}
      {clase === "pedidos" && compra && (
        <button type="button" className="btn small secondary" disabled={!!haciendo}
          onClick={() => void hacer(documentos, (d) => api.post(`/compras/pedidos/${d.id}/reclamar`, {}), (n) => (n === 1 ? "Entrega reclamada al proveedor." : `Entrega reclamada en ${n} pedidos.`))}>
          Reclamar entrega
        </button>
      )}
      {clase === "albaranes" && factura && ir && deUno && <button type="button" className="btn small" disabled={demasiados} onClick={() => ir(`/facturas-compra/nuevo?albaranes=${ids}`)}>Registrar factura</button>}
      {abonables && factura && ir && deUno && <button type="button" className="btn small" disabled={demasiados} onClick={() => ir(`/facturas-compra/nuevo?devoluciones=${ids}`)}>Registrar abono</button>}
      <DocumentosJuntos clase={JUNTOS[clase]} sinEnviar={!compra || clase === "albaranes"} documentos={documentos} onEnviados={clase === "pedidos" ? onHecho : undefined} />
      <button type="button" className="btn small terciario" onClick={onQuitar}>Quitar la selección</button>
      {demasiados && <span className="mal">Máximo: {MAXIMO_ELEGIDOS} {CLASES_COMPRA[clase].varios}.</span>}
      <EstadoUnoAUno haciendo={haciendo} fallos={fallos} ficha={CLASES_COMPRA[clase].ficha} />
    </div>
  );
}
