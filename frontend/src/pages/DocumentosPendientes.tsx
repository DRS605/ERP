import { useEffect, useMemo, useState } from "react";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { Campo, SelectorMaestro } from "../components/Ficha";
import { CabeceraPendientes, dias, EstadoUnoAUno, Menor, TablaPendientes, usePendientes, useUnoAUno, type ColumnaPendiente, type DocumentoElegible } from "../components/InformePendientes";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import {
  CLASES, claseDe, cuantos, filtrosDe, filtrosPara, MAXIMO_ELEGIDOS, rutaDeBloque, rutaInforme, SITUACIONES,
  type AlbaranPendiente, type ClasePendiente, type FiltrosPendientes, type PedidoPendiente, type PresupuestoPendiente,
} from "../lib/documentosPendientes";
import { cantidad, eur, fecha } from "../lib/format";
import { hoyIso, masDias } from "../lib/hoy";
import { leerMaestrosFiltro, SIN_MAESTROS_FILTRO, type MaestrosFiltro } from "../lib/maestrosFiltro";
import { useAnotarConsulta, useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";

type Fila = PresupuestoPendiente | PedidoPendiente | AlbaranPendiente;

const Situacion = ({ valor }: { valor: string }) => <span className={`pill ${SITUACIONES[valor]?.clase ?? ""}`.trim()}>{SITUACIONES[valor]?.nombre ?? valor}</span>;

function columnasPresupuestos(): ColumnaPendiente<PresupuestoPendiente>[] {
  return [
    { titulo: "Presupuesto", celda: (p) => <><Enlace a={`/presupuestos/${p.id}`} className="mono entero">{p.numero}</Enlace>{p.referencia && <Menor>{p.referencia}</Menor>}</> },
    { titulo: "Fecha", celda: (p) => fecha(p.fecha) },
    { titulo: "Cliente", texto: true, celda: (p) => <>{p.clienteId ? <Enlace a={`/clientes/${p.clienteId}`}>{p.cliente}</Enlace> : p.cliente}{p.comercial && <Menor>{p.comercial}</Menor>}</> },
    { titulo: "Situación", celda: (p) => <Situacion valor={p.situacion} /> },
    { titulo: "Envío", celda: (p) => (p.diasDesdeEnvio === null ? "Sin enviar" : p.diasDesdeEnvio === 0 ? "Hoy" : `Hace ${dias(p.diasDesdeEnvio)}`) },
    {
      titulo: "Validez",
      celda: (p) => <>{fecha(p.validez)}{p.diasRestantes !== null && <Menor>{p.diasRestantes < 0 ? <span className="mal">Vencida hace {dias(-p.diasRestantes)}</span> : p.diasRestantes === 0 ? "Vence hoy" : `Vence en ${dias(p.diasRestantes)}`}</Menor>}</>,
    },
    { titulo: "Importe", num: true, celda: (p) => eur(p.importe), total: (t) => eur(t.importe) },
  ];
}

function columnasPedidos(porArticulo: boolean): ColumnaPendiente<PedidoPendiente>[] {
  return [
    {
      titulo: "Entrega",
      celda: ({ linea: l, diasDeRetraso }) => (
        <>{l.fechaEntrega ? fecha(l.fechaEntrega) : "Sin fecha"}{l.urgente && " "}{l.urgente && <span className="pill err">Urgente</span>}{diasDeRetraso > 0 && <Menor><span className="mal">{dias(diasDeRetraso)} de retraso</span></Menor>}</>
      ),
    },
    { titulo: "Pedido", celda: ({ linea: l }) => <><Enlace a={`/pedidos-venta/${l.pedidoId}`} className="mono entero">{l.pedido}</Enlace>{l.referencia && <Menor>{l.referencia}</Menor>}</> },
    { titulo: "Cliente", texto: true, celda: ({ linea: l }) => <><Enlace a={`/clientes/${l.clienteId}`}>{l.cliente}</Enlace>{l.comercial && <Menor>{l.comercial}</Menor>}</> },
    { titulo: "Artículo", texto: true, celda: ({ linea: l }) => <>{l.productoId ? <Enlace a={`/productos/${l.productoId}`}>{l.descripcion}</Enlace> : l.descripcion}{l.codigo && <Menor><span className="mono">{l.codigo}</span></Menor>}</> },
    {
      titulo: "Pendiente", num: true, celda: ({ linea: l }) => <>{cantidad(l.pendiente)}{l.unidad ? ` ${l.unidad}` : ""}{l.servida > 0 && <Menor>Servida: {cantidad(l.servida)} de {cantidad(l.pedida)}</Menor>}</>,
      total: (t) => (porArticulo && t.cantidad !== null ? cantidad(t.cantidad) : ""),
    },
    {
      titulo: "Disponible", num: true,
      celda: ({ linea: l, porRecibir }) => l.disponible !== null && <><span className={l.falta > 0 ? "mal" : undefined}>{cantidad(l.disponible)}</span>{l.falta > 0 && <Menor>Falta: {cantidad(l.falta)}{porRecibir > 0 && ` · Por recibir: ${cantidad(porRecibir)}`}</Menor>}</>,
      total: (t) => (porArticulo && t.disponible !== null ? <>{cantidad(t.disponible)}{(t.porRecibir ?? 0) > 0 && <Menor>Por recibir: {cantidad(t.porRecibir!)}</Menor>}</> : ""),
    },
    { titulo: "Kg netos", num: true, celda: ({ linea: l }) => l.kilos !== null && cantidad(l.kilos), total: (t) => (t.kilos !== null ? cantidad(t.kilos) : "") },
    { titulo: "Importe", num: true, celda: ({ linea: l }) => eur(l.importe), total: (t) => eur(t.importe) },
  ];
}

function columnasAlbaranes(): ColumnaPendiente<AlbaranPendiente>[] {
  return [
    { titulo: "Albarán", celda: (a) => <><Enlace a={`/albaranes/${a.id}`} className="mono entero">{a.numero}</Enlace>{a.referencia && <Menor>{a.referencia}</Menor>}</> },
    { titulo: "Fecha", celda: (a) => <>{fecha(a.fecha)}<Menor>{a.dias === 0 ? "Hoy" : `Hace ${dias(a.dias)}`}</Menor></> },
    { titulo: "Cliente", texto: true, celda: (a) => <><Enlace a={`/clientes/${a.clienteId}`}>{a.cliente}</Enlace>{a.pagadorId !== a.clienteId && <Menor>Facturar a: {a.pagador}</Menor>}{a.comercial && <Menor>{a.comercial}</Menor>}</> },
    { titulo: "Pedido", celda: (a) => <DocumentosEnlazados documentos={a.pedidos} base="/pedidos-venta" /> },
    { titulo: "Situación", celda: (a) => <><Situacion valor={a.situacion} />{" "}{a.situacion === "FueraDePlazo" && a.sinPrecio > 0 && <Situacion valor="SinPrecio" />}{a.estado === "FacturadoParcial" && <span className="pill">Facturado en parte</span>}</> },
    { titulo: "Plazo", celda: (a) => <span className={a.situacion === "FueraDePlazo" ? "mal" : undefined}>{fecha(a.plazo)}</span> },
    { titulo: "Pendiente", num: true, celda: (a) => <>{eur(a.importe)}{a.importe !== a.base && <Menor>de {eur(a.base)}</Menor>}</>, total: (t) => eur(t.importe) },
  ];
}

const elegidoDe = (clase: ClasePendiente, x: Fila): DocumentoElegible => {
  if (clase === "pedidos") {
    const { linea: l } = x as PedidoPendiente;
    return { id: l.pedidoId, numeroCompleto: l.pedido, clienteNombre: l.cliente, importe: l.importe, situacion: "" };
  }
  const d = x as PresupuestoPendiente | AlbaranPendiente;
  return { id: d.id, numeroCompleto: d.numero, clienteNombre: d.cliente, importe: d.importe, situacion: d.situacion };
};

/** Documentos de venta pendientes: presupuestos sin respuesta, pedidos por servir con las existencias que los cubren y albaranes por facturar con su plazo. */
export function DocumentosPendientes() {
  const inicial = useConsulta();
  const ir = useIr();
  const [clase, setClase] = useState<ClasePendiente>(() => claseDe(inicial.get("ver")));
  const [f, setF] = useState<FiltrosPendientes>(() => filtrosDe(inicial));
  const [cliente, setCliente] = useState("");
  const [maestros, setMaestros] = useState<MaestrosFiltro>(SIN_MAESTROS_FILTRO);
  useAnotarConsulta(consultaDe({ ver: clase, ...f }));
  const p = usePendientes<Fila>({ clase, ruta: (formato, resumen) => rutaInforme(clase, f, formato, resumen), fichero: `${clase}-pendientes`, escribiendo: !!f.texto, documentoDe: (x) => elegidoDe(clase, x) });
  useEffect(() => void leerMaestrosFiltro().then(setMaestros), []);
  // Con el cliente en la dirección falta su nombre.
  useEffect(() => {
    if (f.cliente && !cliente) api.get<Cliente>(`/clientes/${f.cliente}`).then((c) => setCliente(c?.nombre ?? "")).catch(() => undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [f.cliente]);

  const c = CLASES[clase];
  const columnas = useMemo(
    () => (clase === "presupuestos" ? columnasPresupuestos() : clase === "pedidos" ? columnasPedidos(p.informe?.agrupacion === "Articulo") : columnasAlbaranes()) as ColumnaPendiente<Fila>[],
    [clase, p.informe?.agrupacion],
  );
  const poner = (cambio: Partial<FiltrosPendientes>) => { setF((antes) => ({ ...antes, ...cambio })); p.limpiar(); };
  const cambiarClase = (otra: ClasePendiente) => { setClase(otra); setF(filtrosPara(otra, f)); p.limpiar(); p.presentar(null); };
  const conFiltros = Object.entries(f).some(([clave, valor]) => valor && clave !== "agrupar");

  return (
    <div className="documentos-pendientes">
      <CabeceraPendientes titulo="Documentos pendientes" clases={CLASES} clase={clase} onClase={cambiarClase} texto={f.texto} onTexto={(texto) => poner({ texto })} pendientes={p} />

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros">
        <div className="rejilla-filtros">
          <div className="campo">
            <label htmlFor="dp_cliente">Cliente</label>
            {f.cliente
              ? <div className="elegido"><span>{cliente}</span> <button type="button" className="btn small terciario" onClick={() => { setCliente(""); poner({ cliente: "" }); }}>Todos</button></div>
              : <BuscadorCliente id="dp_cliente" onElegir={(x) => { setCliente(x.nombre); poner({ cliente: x.id }); }} />}
          </div>
          <div className="campo"><label htmlFor="dp_desde">{c.fechas[0]}</label><input id="dp_desde" type="date" value={f.desde} onChange={(e) => poner({ desde: e.target.value })} /></div>
          <div className="campo"><label htmlFor="dp_hasta">{c.fechas[1]}</label><input id="dp_hasta" type="date" value={f.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></div>
          <div className="campo"><label htmlFor="dp_comercial">Comercial</label><SelectorMaestro id="dp_comercial" valor={f.comercial} opciones={maestros.comerciales} onCambio={(v) => poner({ comercial: v })} vacioTexto="Todos" /></div>
          <div className="campo"><label htmlFor="dp_zona">Zona de reparto</label><SelectorMaestro id="dp_zona" valor={f.zona} opciones={maestros.zonas} onCambio={(v) => poner({ zona: v })} vacioTexto="Todas" /></div>
          {c.conAlmacen && maestros.almacenes.length > 1 && <div className="campo"><label htmlFor="dp_almacen">Almacén</label><SelectorMaestro id="dp_almacen" valor={f.almacen} opciones={maestros.almacenes} onCambio={(v) => poner({ almacen: v })} vacioTexto="Todos" /></div>}
          <div className="campo">
            <label htmlFor="dp_agrupar">Agrupar por</label>
            <select id="dp_agrupar" value={f.agrupar || c.habitual} onChange={(e) => poner({ agrupar: e.target.value === c.habitual ? "" : e.target.value })}>{c.agrupar.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}</select>
          </div>
        </div>
      </section>

      <TablaPendientes
        pendientes={p} datos={c} columnas={columnas} situaciones={SITUACIONES} situacion={f.situacion} onSituacion={(situacion) => poner({ situacion })} conFiltros={conFiltros}
        claveDe={(x, i) => (clase === "pedidos" ? (x as PedidoPendiente).linea.lineaId : `${elegidoDe(clase, x).id}|${i}`)}
      >
        {p.marcados.length > 0 && <Acciones clase={clase} documentos={p.marcados} ir={ir} onHecho={p.recargar} onQuitar={p.limpiar} />}
      </TablaPendientes>
    </div>
  );
}

/** Lo que se hace con los documentos seleccionados. */
function Acciones({ clase, documentos, ir, onHecho, onQuitar }: { clase: ClasePendiente; documentos: DocumentoElegible[]; ir?: (ruta: string) => void; onHecho: () => void; onQuitar: () => void }) {
  const { haciendo, fallos, hacer } = useUnoAUno(onHecho);
  const [dialogo, setDialogo] = useState<"validez" | "rechazar" | "cerrar" | null>(null);
  const [validez, setValidez] = useState(masDias(hoyIso(), 30));
  const puede = sesion.tienePermiso("factura.emitir");
  const aMedias = documentos.filter((d) => d.situacion === "AceptadoEnParte");
  const abiertos = documentos.filter((d) => d.situacion !== "AceptadoEnParte");
  const demasiados = documentos.length > MAXIMO_ELEGIDOS;
  const importe = documentos.reduce((t, d) => t + d.importe, 0);

  return (
    <div className="barra-elegidos" role="toolbar" aria-label={`Acciones con los ${CLASES[clase].varios} seleccionados`}>
      <strong>{documentos.length === 1 ? "1 seleccionado" : `${documentos.length} seleccionados`} · {eur(importe)}</strong>
      {puede && ir && clase === "pedidos" && <button type="button" className="btn small" disabled={demasiados} onClick={() => ir(rutaDeBloque("pedidos", documentos.map((d) => d.id)))}>Generar albaranes</button>}
      {puede && ir && clase === "albaranes" && <button type="button" className="btn small" disabled={demasiados} onClick={() => ir(rutaDeBloque("albaranes", documentos.map((d) => d.id)))}>Facturar</button>}
      <DocumentosJuntos clase={clase === "presupuestos" ? "presupuesto" : clase === "pedidos" ? "pedido" : "albaran"} documentos={documentos} onEnviados={clase === "presupuestos" ? onHecho : undefined} />
      {puede && clase === "presupuestos" && abiertos.length > 0 && (
        <>
          <button type="button" className="btn small secondary" disabled={!!haciendo} onClick={() => setDialogo("validez")}>Modificar validez</button>
          <button type="button" className="btn small secondary" disabled={!!haciendo} onClick={() => setDialogo("rechazar")}>Rechazar</button>
        </>
      )}
      {puede && clase === "presupuestos" && aMedias.length > 0 && <button type="button" className="btn small secondary" disabled={!!haciendo} onClick={() => setDialogo("cerrar")}>Cerrar pendiente</button>}
      <button type="button" className="btn small terciario" onClick={onQuitar}>Quitar la selección</button>
      {demasiados && clase !== "presupuestos" && <span className="mal">Máximo: {MAXIMO_ELEGIDOS} {CLASES[clase].varios}.</span>}
      <EstadoUnoAUno haciendo={haciendo} fallos={fallos} ficha={CLASES[clase].ficha} />
      {dialogo === "validez" && (
        <Modal titulo={`Modificar validez de ${cuantos("presupuestos", abiertos.length)}`} textoGuardar="Modificar" onCerrar={() => setDialogo(null)}
          onGuardar={() => {
            if (!validez) throw new Error("Indica la fecha de validez.");
            setDialogo(null);
            void hacer(abiertos, (d) => api.put(`/presupuestos/${d.id}/validez`, { validez }), (n) => (n === 1 ? "Validez modificada." : `Validez modificada en ${n} presupuestos.`));
          }}>
          <div className="rejilla"><Campo etiqueta="Válido hasta" id="dp_validez" ancho={3}><input id="dp_validez" type="date" min={hoyIso()} value={validez} onChange={(e) => setValidez(e.target.value)} /></Campo></div>
        </Modal>
      )}
      {dialogo === "rechazar" && (
        <DialogoMotivo titulo={`Rechazar ${cuantos("presupuestos", abiertos.length)}`} textoAceptar="Rechazar" onCancelar={() => setDialogo(null)}
          onAceptar={(motivo) => { setDialogo(null); void hacer(abiertos, (d) => api.post(`/presupuestos/${d.id}/rechazar`, { motivo }), (n) => (n === 1 ? "Presupuesto rechazado." : `${n} presupuestos rechazados.`)); }} />
      )}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar lo pendiente de ${cuantos("presupuestos", aMedias.length)}`} textoAceptar="Cerrar pendiente" onCancelar={() => setDialogo(null)}
          onAceptar={(motivo) => { setDialogo(null); void hacer(aMedias, (d) => api.post(`/presupuestos/${d.id}/cerrar`, { motivo }), (n) => (n === 1 ? "Presupuesto cerrado." : `${n} presupuestos cerrados.`)); }} />
      )}
    </div>
  );
}
