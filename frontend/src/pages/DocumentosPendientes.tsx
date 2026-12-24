import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DocumentosJuntos } from "../components/DocumentosJuntos";
import { DocumentosEnlazados, Enlace } from "../components/Enlace";
import { Campo, SelectorMaestro } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { Modal } from "../components/Modal";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import {
  CLASES, claseDe, cuantos, filtrosDe, filtrosPara, MAXIMO_ELEGIDOS, rutaDeBloque, rutaInforme, SITUACIONES,
  type AlbaranPendiente, type CifraPendiente, type ClasePendiente, type FiltrosPendientes, type GrupoPendiente, type InformePendientes, type PedidoPendiente, type PresupuestoPendiente, type TotalesPendientes,
} from "../lib/documentosPendientes";
import { cantidad, eur, fecha } from "../lib/format";
import { hoyIso, masDias } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { leerMaestrosFiltro, SIN_MAESTROS_FILTRO, type MaestrosFiltro } from "../lib/maestrosFiltro";
import { useAnotarConsulta, useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Cliente } from "../lib/tipos";
import { useToast } from "../lib/toast";

/** A partir de cuántas líneas se enseñan primero solo los totales de cada grupo. */
const PLEGAR_DESDE = 800;

type Fila = PresupuestoPendiente | PedidoPendiente | AlbaranPendiente;
/** El documento de una fila, para hacer algo con él. */
interface Elegido { id: string; numeroCompleto: string; clienteNombre: string; importe: number; situacion: string }
interface ColumnaPendiente<T> { titulo: string; num?: boolean; texto?: boolean; celda: (x: T) => ReactNode; total?: (t: TotalesPendientes) => ReactNode }

const dias = (n: number) => (n === 1 ? "1 día" : `${n} días`);
const Situacion = ({ valor }: { valor: string }) => <span className={`pill ${SITUACIONES[valor]?.clase ?? ""}`.trim()}>{SITUACIONES[valor]?.nombre ?? valor}</span>;
const Menor = ({ children }: { children: ReactNode }) => <span className="detalle-cliente">{children}</span>;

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

const elegidoDe = (clase: ClasePendiente, x: Fila): Elegido => {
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
  const toast = useToast();
  const [clase, setClase] = useState<ClasePendiente>(() => claseDe(inicial.get("ver")));
  const [f, setF] = useState<FiltrosPendientes>(() => filtrosDe(inicial));
  const [cliente, setCliente] = useState("");
  const [maestros, setMaestros] = useState<MaestrosFiltro>(SIN_MAESTROS_FILTRO);
  const [leido, setLeido] = useState<{ clase: ClasePendiente; informe: InformePendientes<Fila> } | null>(null);
  const [error, setError] = useState("");
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  /** Null = según lo largo que sea el informe. */
  const [resumen, setResumen] = useState<boolean | null>(null);
  /** Los grupos que se han abierto en el resumen, o plegado en el detalle. */
  const [cambiados, setCambiados] = useState<Set<string>>(new Set());
  useAnotarConsulta(consultaDe({ ver: clase, ...f }));

  const ruta = rutaInforme(clase, f);
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<InformePendientes<Fila>>(ruta)
      .then((informe) => { if (vigente) { setLeido({ clase, informe }); setError(""); } })
      .catch((e: Error) => { if (vigente) { setLeido(null); setError(e.message); } });
    return () => { vigente = false; };
  }, [ruta, clase]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, f.texto ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  useEffect(() => void leerMaestrosFiltro().then(setMaestros), []);
  // Con el cliente en la dirección falta su nombre.
  useEffect(() => {
    if (f.cliente && !cliente) api.get<Cliente>(`/clientes/${f.cliente}`).then((c) => setCliente(c?.nombre ?? "")).catch(() => undefined);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [f.cliente]);

  const c = CLASES[clase];
  const informe = leido?.clase === clase ? leido.informe : null;
  const plegado = resumen ?? (informe?.totales.lineas ?? 0) > PLEGAR_DESDE;
  const agrupado = !!informe && informe.agrupacion !== "Ninguna";
  const columnas = useMemo(
    () => (clase === "presupuestos" ? columnasPresupuestos() : clase === "pedidos" ? columnasPedidos(informe?.agrupacion === "Articulo") : columnasAlbaranes()) as ColumnaPendiente<Fila>[],
    [clase, informe?.agrupacion],
  );
  const documentos = useMemo(() => {
    const porId = new Map<string, Elegido>();
    for (const x of (informe?.grupos ?? []).flatMap((g) => g.lineas)) {
      const d = elegidoDe(clase, x);
      const antes = porId.get(d.id);
      porId.set(d.id, antes ? { ...antes, importe: antes.importe + d.importe } : d);
    }
    return porId;
  }, [informe, clase]);
  const marcados = [...documentos.values()].filter((d) => elegidos.has(d.id));

  const poner = (cambio: Partial<FiltrosPendientes>) => { setF((antes) => ({ ...antes, ...cambio })); setElegidos(new Set()); setCambiados(new Set()); };
  const cambiarClase = (otra: ClasePendiente) => { setClase(otra); setF(filtrosPara(otra, f)); setElegidos(new Set()); setCambiados(new Set()); setResumen(null); };
  const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));
  const descargar = (formato: "pdf" | "csv") => descargarListado(rutaInforme(clase, f, formato, plegado && agrupado), `${clase}-pendientes-${hoyIso().replace(/-/g, "")}.${formato}`).catch((e: Error) => toast(e.message, "err"));
  const conFiltros = Object.entries(f).some(([clave, valor]) => valor && clave !== "agrupar");
  const alAcabar = () => { setElegidos(new Set()); cargar(); };

  return (
    <div className="documentos-pendientes">
      <div className="cabecera-lista">
        <h1>Documentos pendientes</h1>
        <div className="acciones-lista">
          {sesion.tienePermiso("datos.exportar") && <button type="button" className="btn small terciario" disabled={!informe?.grupos.length} onClick={() => void descargar("csv")}>Hoja de cálculo</button>}
          <button type="button" className="btn small secondary" disabled={!informe?.grupos.length} onClick={() => void descargar("pdf")}>Imprimir</button>
        </div>
      </div>
      <div className="acciones-lista filtros-lista">
        <div className="segmentado" role="group" aria-label="Clase de documento">
          {(Object.keys(CLASES) as ClasePendiente[]).map((x) => <button key={x} type="button" className={clase === x ? "activo" : ""} aria-pressed={clase === x} onClick={() => clase !== x && cambiarClase(x)}>{CLASES[x].nombre}</button>)}
        </div>
        <input className="buscador" type="search" aria-label={`Buscar ${c.varios}`} placeholder="Buscar" value={f.texto} onChange={(e) => poner({ texto: e.target.value })} />
      </div>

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

      {error && <p className="aviso error" role="alert">{error}</p>}
      {!informe && !error && <p className="muted" role="status">Cargando…</p>}
      {informe && (
        <>
          <div className="cifras-riesgo cifras-informe cifras-filtro" role="group" aria-label="Situación">
            <CifraFiltro cifra={informe.total} nombre="Total" clase={clase} activa={!f.situacion} onElegir={() => poner({ situacion: "" })} />
            {informe.situaciones.map((s) => <CifraFiltro key={s.situacion} cifra={s} nombre={SITUACIONES[s.situacion]?.nombre ?? s.situacion} tono={SITUACIONES[s.situacion]?.clase} clase={clase} activa={f.situacion === s.situacion} onElegir={() => poner({ situacion: f.situacion === s.situacion ? "" : s.situacion })} />)}
          </div>
          {informe.hayMas && <p className="aviso" role="note">Demasiados resultados. Reduce las fechas o afina la búsqueda.</p>}
          {marcados.length > 0 && <Acciones clase={clase} documentos={marcados} ir={ir} onHecho={alAcabar} onQuitar={() => setElegidos(new Set())} />}
          <section className="tarjeta-lista tarjeta-seccion">
            {informe.grupos.length === 0 ? <p className="vacio-ficha">{conFiltros ? "Sin resultados." : c.vacio}</p> : (
              <>
                {agrupado && (
                  <div className="segmentado detalle-o-resumen" role="group" aria-label="Presentación">
                    <button type="button" className={plegado ? "" : "activo"} aria-pressed={!plegado} onClick={() => { setResumen(false); setCambiados(new Set()); }}>Detalle</button>
                    <button type="button" className={plegado ? "activo" : ""} aria-pressed={plegado} onClick={() => { setResumen(true); setCambiados(new Set()); }}>Resumen</button>
                  </div>
                )}
                <div className="tabla-desplazable">
                  <table className="tabla-ficha tabla-riesgo tabla-pendientes" aria-label={`${c.nombre} pendientes`}>
                    <thead>
                      <tr>
                        <th><MarcaFilas claves={[...documentos.keys()]} elegidos={elegidos} onMarcar={marcar} etiqueta="Seleccionar todos" /></th>
                        {columnas.map((x) => <th key={x.titulo} className={x.num ? "num" : undefined}>{x.titulo}</th>)}
                      </tr>
                    </thead>
                    {informe.grupos.map((g) => {
                      const abierto = !agrupado || plegado === cambiados.has(g.clave);
                      return <Grupo key={g.clave} grupo={g} clase={clase} columnas={columnas} agrupado={agrupado} abierto={abierto} elegidos={elegidos} onMarcar={marcar} onAbrir={() => setCambiados((antes) => marcarFilas(antes, [g.clave], !antes.has(g.clave)))} />;
                    })}
                    <tfoot>
                      <tr className="fila-total"><td /><td colSpan={primerTotal(columnas)}>Total · {cuantos(clase, informe.totales.documentos)}</td><Totales columnas={columnas} totales={informe.totales} /></tr>
                    </tfoot>
                  </table>
                </div>
              </>
            )}
          </section>
        </>
      )}
    </div>
  );
}

/** Cuántas columnas van antes de la primera que se suma. */
const primerTotal = (columnas: ColumnaPendiente<Fila>[]) => columnas.findIndex((x) => x.total);

function Totales({ columnas, totales }: { columnas: ColumnaPendiente<Fila>[]; totales: TotalesPendientes }) {
  return <>{columnas.slice(primerTotal(columnas)).map((x) => <td key={x.titulo} data-titulo={x.titulo} className={x.num ? "num" : undefined}>{x.total?.(totales)}</td>)}</>;
}

/** Una situación, con cuántos documentos hay en ella y cuánto suman: al pulsarla se ven solo esos. */
function CifraFiltro({ cifra, nombre, tono, clase, activa, onElegir }: { cifra: CifraPendiente; nombre: string; tono?: string; clase: ClasePendiente; activa: boolean; onElegir: () => void }) {
  return (
    <button type="button" className={`cifra-riesgo cifra-boton${activa ? " activa" : ""}`} aria-pressed={activa} onClick={onElegir}>
      <span className="cifra-titulo">{nombre}</span>
      <strong className={`cifra-valor${cifra.documentos > 0 && tono === "err" ? " neg" : cifra.documentos > 0 && tono === "warn" ? " warn" : ""}`}>{eur(cifra.importe)}</strong>
      <span className="cifra-detalle">{cuantos(clase, cifra.documentos)}</span>
    </button>
  );
}

interface PropsGrupo { grupo: GrupoPendiente<Fila>; clase: ClasePendiente; columnas: ColumnaPendiente<Fila>[]; agrupado: boolean; abierto: boolean; elegidos: Set<string>; onMarcar: (claves: string[], marcado: boolean) => void; onAbrir: () => void }

function Grupo({ grupo: g, clase, columnas, agrupado, abierto, elegidos, onMarcar, onAbrir }: PropsGrupo) {
  const claves = useMemo(() => [...new Set(g.lineas.map((x) => elegidoDe(clase, x).id))], [g, clase]);
  return (
    <tbody aria-label={agrupado ? g.nombre : undefined}>
      {agrupado && (
        <tr className="fila-grupo">
          <th><MarcaFilas claves={claves} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Seleccionar ${g.nombre}`} /></th>
          <th colSpan={primerTotal(columnas)} scope="rowgroup">
            <button type="button" className="plegar" aria-expanded={abierto} onClick={onAbrir}>{g.nombre}</button> <span className="cuenta-grupo">{cuantos(clase, g.totales.documentos)}</span>
          </th>
          <Totales columnas={columnas} totales={g.totales} />
        </tr>
      )}
      {abierto && g.lineas.map((x, i) => {
        const d = elegidoDe(clase, x);
        // De un pedido puede haber varias líneas seguidas.
        return (
          <tr key={clase === "pedidos" ? (x as PedidoPendiente).linea.lineaId : `${d.id}|${i}`} className={elegidos.has(d.id) ? "elegida" : undefined}>
            <td><MarcaFilas claves={[d.id]} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Seleccionar ${d.numeroCompleto}`} /></td>
            {columnas.map((col) => <td key={col.titulo} data-titulo={col.titulo} className={col.num ? "num" : col.texto ? "texto" : undefined}>{col.celda(x)}</td>)}
          </tr>
        );
      })}
    </tbody>
  );
}

interface Fallo { documento: Elegido; motivo: string }

/** Lo que se hace con los documentos seleccionados. */
function Acciones({ clase, documentos, ir, onHecho, onQuitar }: { clase: ClasePendiente; documentos: Elegido[]; ir?: (ruta: string) => void; onHecho: () => void; onQuitar: () => void }) {
  const toast = useToast();
  const [dialogo, setDialogo] = useState<"validez" | "rechazar" | "cerrar" | null>(null);
  const [validez, setValidez] = useState(masDias(hoyIso(), 30));
  const [haciendo, setHaciendo] = useState<{ van: number; total: number } | null>(null);
  const [fallos, setFallos] = useState<Fallo[]>([]);
  const puede = sesion.tienePermiso("factura.emitir");
  const aMedias = documentos.filter((d) => d.situacion === "AceptadoEnParte");
  const abiertos = documentos.filter((d) => d.situacion !== "AceptadoEnParte");
  const demasiados = documentos.length > MAXIMO_ELEGIDOS;
  const importe = documentos.reduce((t, d) => t + d.importe, 0);

  async function hacer(cuales: Elegido[], uno: (d: Elegido) => Promise<unknown>, hecho: (n: number) => string) {
    setDialogo(null);
    const malos: Fallo[] = [];
    for (const [i, d] of cuales.entries()) {
      setHaciendo({ van: i + 1, total: cuales.length });
      await uno(d).catch((e: unknown) => malos.push({ documento: d, motivo: e instanceof Error ? e.message : "Sin respuesta del servidor." }));
    }
    setHaciendo(null);
    setFallos(malos);
    const bien = cuales.length - malos.length;
    if (bien > 0) toast(hecho(bien), "ok");
    // Con alguno sin hacer, la selección se queda para verlo.
    if (malos.length === 0) onHecho();
  }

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
      {haciendo && <span role="status">{haciendo.van} de {haciendo.total}…</span>}
      {fallos.length > 0 && (
        <div className="aviso error" role="alert">
          {fallos.length === 1 ? "1 sin modificar:" : `${fallos.length} sin modificar:`}
          <ul>{fallos.map(({ documento: d, motivo }) => <li key={d.id}><Enlace a={`${CLASES[clase].ficha}/${d.id}`} className="mono">{d.numeroCompleto}</Enlace> de {d.clienteNombre}: {motivo}</li>)}</ul>
        </div>
      )}
      {dialogo === "validez" && (
        <Modal titulo={`Modificar validez de ${cuantos("presupuestos", abiertos.length)}`} textoGuardar="Modificar" onCerrar={() => setDialogo(null)}
          onGuardar={() => {
            if (!validez) throw new Error("Indica la fecha de validez.");
            void hacer(abiertos, (d) => api.put(`/presupuestos/${d.id}/validez`, { validez }), (n) => (n === 1 ? "Validez modificada." : `Validez modificada en ${n} presupuestos.`));
          }}>
          <div className="rejilla"><Campo etiqueta="Válido hasta" id="dp_validez" ancho={3}><input id="dp_validez" type="date" min={hoyIso()} value={validez} onChange={(e) => setValidez(e.target.value)} /></Campo></div>
        </Modal>
      )}
      {dialogo === "rechazar" && (
        <DialogoMotivo titulo={`Rechazar ${cuantos("presupuestos", abiertos.length)}`} textoAceptar="Rechazar" onCancelar={() => setDialogo(null)}
          onAceptar={(motivo) => void hacer(abiertos, (d) => api.post(`/presupuestos/${d.id}/rechazar`, { motivo }), (n) => (n === 1 ? "Presupuesto rechazado." : `${n} presupuestos rechazados.`))} />
      )}
      {dialogo === "cerrar" && (
        <DialogoMotivo titulo={`Cerrar lo pendiente de ${cuantos("presupuestos", aMedias.length)}`} textoAceptar="Cerrar pendiente" onCancelar={() => setDialogo(null)}
          onAceptar={(motivo) => void hacer(aMedias, (d) => api.post(`/presupuestos/${d.id}/cerrar`, { motivo }), (n) => (n === 1 ? "Presupuesto cerrado." : `${n} presupuestos cerrados.`))} />
      )}
    </div>
  );
}
