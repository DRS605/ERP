import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { EnlaceLote } from "../components/EnlaceLote";
import { Campo, Ficha, SelectorMaestro } from "../components/Ficha";
import { LineasAlmacen } from "../components/LineasAlmacen";
import { LineasTraspaso, RecepcionesTraspaso } from "../components/LineasTraspaso";
import { RecibirTraspaso } from "../components/RecibirTraspaso";
import { almacenDePartida, almacenesDeEntrada, leerAlmacenes, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import {
  cuerpoLineas, datosTipo, esTipoDocumento, estadoDocumento, lineaEscrita, lineasCopiadas, lineasDe, lineasPropuestas, motivoVale, nombreTipoDocumento, rutaDocumentoNuevo, TIPOS_SUELTOS, useMotivosAlmacen,
  type ArticuloLinea, type DocumentoAlmacen, type LineaEscrita, type PropuestaBaja, type TipoDocumento,
} from "../lib/documentosAlmacen";
import { cantidad, eur, eurPrecio, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen, DestinosConsumo } from "../lib/movimientosStock";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import type { Transportista } from "../lib/transportistas";
import { cantidadCon } from "../lib/unidades";

interface Props {
  /** El documento que se abre; null para hacer uno nuevo. */
  id: string | null;
  /** De un documento nuevo, lo que ya se sabe: ?tipo=, ?almacenId=, ?almacenDestinoId=, ?baja=caducado, ?loteId=, ?productoId=, ?copia=. */
  consulta: URLSearchParams;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
  /** Guardado o registrado: se abre como ha quedado. */
  onGuardado: (documento: DocumentoAlmacen, mensaje: string) => void;
  onEliminado: () => void;
  /** El que se hace si la dirección no lo dice. */
  tipoNuevo?: TipoDocumento;
}

interface Cabecera {
  tipo: TipoDocumento;
  almacenId: string;
  motivoId: string;
  fecha: string;
  proveedorId: string;
  referencia: string;
  persona: string;
  centroCosteId: string;
  proyectoId: string;
  observaciones: string;
  // De un traspaso.
  almacenDestinoId: string;
  recepcionAparte: boolean;
  transportistaId: string;
  matricula: string;
  bultos: string;
}
const cabeceraVacia = (tipo: TipoDocumento, almacenId: string, almacenDestinoId = ""): Cabecera => ({
  tipo, almacenId, motivoId: "", fecha: hoyIso(), proveedorId: "", referencia: "", persona: "", centroCosteId: "", proyectoId: "", observaciones: "",
  almacenDestinoId, recepcionAparte: true, transportistaId: "", matricula: "", bultos: "",
});
const cabeceraDe = (d: DocumentoAlmacen): Cabecera => ({
  tipo: d.tipo, almacenId: d.almacenId, motivoId: d.motivoId, fecha: d.fecha, proveedorId: d.proveedorId ?? "", referencia: d.referencia ?? "", persona: d.persona ?? "",
  centroCosteId: d.centroCosteId ?? "", proyectoId: d.proyectoId ?? "", observaciones: d.observaciones ?? "",
  almacenDestinoId: d.almacenDestinoId ?? "", recepcionAparte: d.recepcionAparte ?? true, transportistaId: d.transportistaId ?? "", matricula: d.matricula ?? "", bultos: d.bultos ? String(d.bultos) : "",
});

/** De dónde se parte: un borrador guardado, una copia, lo que hay que dar de baja o nada. */
interface Partida { documento: DocumentoAlmacen | null; cabecera: Cabecera; lineas: LineaEscrita[]; claseMotivo?: "Caducidad" }

/** Un documento de almacén: en borrador se escribe, y registrado o anulado se lee. */
export function FichaDocumentoAlmacen({ id, consulta, onCerrar, onCambio, onGuardado, onEliminado, tipoNuevo = "Entrada" }: Props) {
  const [partida, setPartida] = useState<Partida | null>(null);
  const [error, setError] = useState("");
  const puede = sesion.tienePermiso("inventario.gestionar");
  const pedido = consulta.toString();

  const cargar = useCallback(async (): Promise<Partida> => {
    if (id) {
      const d = await api.get<DocumentoAlmacen>(`/inventario/documentos/${id}`);
      return { documento: d, cabecera: cabeceraDe(d), lineas: lineasDe(d) };
    }
    const q = new URLSearchParams(pedido);
    const [tipo, almacenId, copia, loteId, productoId] = [q.get("tipo"), q.get("almacenId") ?? "", q.get("copia"), q.get("loteId"), q.get("productoId")];
    if (copia) {
      const d = await api.get<DocumentoAlmacen>(`/inventario/documentos/${copia}`);
      return { documento: null, cabecera: { ...cabeceraDe(d), fecha: hoyIso(), referencia: "", bultos: "" }, lineas: lineasCopiadas(d) };
    }
    if (q.get("baja") || loteId) {
      const propuestas = await api.get<PropuestaBaja[]>(`/inventario/documentos/propuesta?${new URLSearchParams({ ...(almacenId && { almacenId }), ...(loteId && { loteId }) })}`);
      const p = propuestas?.[0];
      return { documento: null, cabecera: cabeceraVacia("Salida", p?.almacenId ?? almacenId), lineas: p ? lineasPropuestas(p) : [], claseMotivo: loteId ? undefined : "Caducidad" };
    }
    const articulo = productoId ? await api.get<ArticuloLinea>(`/productos/${productoId}`) : null;
    return { documento: null, cabecera: cabeceraVacia(esTipoDocumento(tipo) ? tipo : tipoNuevo, almacenId, q.get("almacenDestinoId") ?? ""), lineas: articulo ? [lineaEscrita({ articulo })] : [] };
  }, [id, pedido, tipoNuevo]);
  useEffect(() => {
    let vigente = true;
    cargar().then((p) => vigente && setPartida(p)).catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [cargar]);

  if (!partida) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Documento de almacén" pestanas={[{ id: "documento", titulo: "Documento", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  const d = partida.documento;
  return puede && (!d || d.estado === "Borrador")
    ? <Editor partida={partida} onCerrar={onCerrar} onGuardado={onGuardado} onEliminado={onEliminado} />
    : d && <Vista documento={d} puede={puede} onCerrar={onCerrar} onCambio={(nuevo) => { setPartida({ ...partida, documento: nuevo }); onCambio(); }} />;
}

function Editor({ partida, onCerrar, onGuardado, onEliminado }: { partida: Partida; onCerrar: () => void; onGuardado: Props["onGuardado"]; onEliminado: () => void }) {
  const { documento } = partida;
  const [cab, setCab] = useState(partida.cabecera);
  const [lineas, setLineas] = useState(partida.lineas);
  const [motivos] = useMotivosAlmacen();
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [articulos, setArticulos] = useState<Map<string, ArticuloLinea>>(new Map());
  const [proveedores, setProveedores] = useState<Opcion[]>([]);
  const [destinos, setDestinos] = useState<DestinosConsumo>({ centros: [], proyectos: [] });
  const [transportistas, setTransportistas] = useState<Transportista[]>([]);
  const [eliminando, setEliminando] = useState(false);
  const tipo = datosTipo(cab.tipo);
  const entrada = cab.tipo === "Entrada";
  const consumo = cab.tipo === "Consumo";
  const traspaso = cab.tipo === "Traspaso";

  useEffect(() => {
    void leerAlmacenes().then(setAlmacenes);
    // Con su ficha se sabe si van por lotes o por números de serie.
    api.get<ArticuloLinea[]>("/productos").then((l) => Array.isArray(l) && setArticulos(new Map(l.map((a) => [a.id, a])))).catch(() => undefined);
  }, []);
  useEffect(() => {
    if (entrada) api.get<Opcion[]>("/proveedores").then((l) => setProveedores(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, [entrada]);
  useEffect(() => {
    if (consumo) api.get<DestinosConsumo>("/inventario/consumos/destinos").then((d) => d?.centros && setDestinos(d)).catch(() => undefined);
  }, [consumo]);
  useEffect(() => {
    if (traspaso) api.get<Transportista[]>("/transportistas").then((l) => setTransportistas(Array.isArray(l) ? l : [])).catch(() => undefined);
  }, [traspaso]);

  // En uno bloqueado no entra nada, pero sí se saca, se gasta y se cuenta.
  // Lo que está en tránsito solo sale de ahí al recibir su traspaso.
  const elegibles = entrada ? almacenesDeEntrada(almacenes) : traspaso ? almacenes.filter((a) => a.tipo !== "Transito") : almacenes;
  const almacenId = cab.almacenId || almacenDePartida(elegibles);
  const hacia = traspaso ? almacenesDeEntrada(almacenes) : [];
  const otros = hacia.filter((a) => a.id !== almacenId);
  const destinoId = cab.almacenDestinoId || (otros.length === 1 ? otros[0].id : "");
  const mismoAlmacen = traspaso && destinoId === almacenId;
  const seEnvia = traspaso && cab.recepcionAparte && !mismoAlmacen;
  const suyos = motivos.filter((m) => (m.activo && motivoVale(m, cab.tipo)) || (m.id === cab.motivoId && documento));
  const propuesto = partida.claseMotivo && suyos.find((m) => m.clase === partida.claseMotivo)?.id;
  const motivoId = cab.motivoId || propuesto || (suyos.length === 1 ? suyos[0].id : "");
  const motivo = motivos.find((m) => m.id === motivoId);
  const escritas = useMemo(() => lineas.map((l) => ({ ...l, articulo: l.articulo && { ...l.articulo, ...articulos.get(l.articulo.id) } })), [lineas, articulos]);

  const poner = (cambio: Partial<Cabecera>) => setCab((c) => ({ ...c, ...cambio }));
  const escribir = (campo: "fecha" | "referencia" | "persona" | "observaciones" | "centroCosteId" | "proyectoId") => (e: { target: { value: string } }) => poner({ [campo]: e.target.value });
  function elegirTipo(nuevo: TipoDocumento) {
    poner({ tipo: nuevo, motivoId: "" });
    // De dónde sale y dónde entra no son lo mismo: se vuelve a decir.
    setLineas((l) => l.map((x) => ({ ...x, origen: "", ubicacionId: "" })));
  }
  function elegirAlmacen(id: string) {
    poner({ almacenId: id });
    setLineas((l) => l.map((x) => ({ ...x, origen: "", ubicacionId: "" })));
  }
  function elegirDestino(id: string) {
    poner({ almacenDestinoId: id });
    setLineas((l) => l.map((x) => ({ ...x, destinoId: "" })));
  }

  const porNombre = (id: string) => almacenes.find((a) => a.id === id)?.nombre;

  async function guardar(registrar: boolean) {
    if (traspaso && !destinoId) throw new Error("Selecciona el almacén de destino.");
    if (!motivoId) throw new Error("Selecciona el motivo.");
    const bultos = cab.bultos.trim() ? Number(cab.bultos) : null;
    if (seEnvia && bultos !== null && (!Number.isInteger(bultos) || bultos < 1)) throw new Error("Los bultos deben ser un número entero.");
    if (registrar && motivo?.pideExplicacion && !cab.observaciones.trim()) throw new Error(`«${motivo.nombre}» exige una explicación en las observaciones.`);
    const cuerpo = {
      tipo: cab.tipo, almacenId, motivoId, fecha: cab.fecha || null, referencia: cab.referencia.trim() || null, persona: cab.persona.trim() || null, observaciones: cab.observaciones.trim() || null,
      proveedorId: (entrada && cab.proveedorId) || null, centroCosteId: (consumo && cab.centroCosteId) || null, proyectoId: (consumo && cab.proyectoId) || null,
      ...(traspaso && {
        almacenDestinoId: destinoId, recepcionAparte: seEnvia, transportistaId: (!mismoAlmacen && cab.transportistaId) || null, matricula: (!mismoAlmacen && cab.matricula.trim()) || null, bultos: mismoAlmacen ? null : bultos,
      }),
      lineas: cuerpoLineas(cab.tipo, escritas), registrar,
    };
    if (registrar && cuerpo.lineas.length === 0) throw new Error("Añade al menos un artículo.");
    const d = documento ? await api.put<DocumentoAlmacen>(`/inventario/documentos/${documento.id}`, cuerpo) : await api.post<DocumentoAlmacen>("/inventario/documentos", cuerpo);
    onGuardado(d, !registrar ? "Borrador guardado." : d.estado === "Enviado" ? `Traspaso enviado: ${d.numero}. Registra la recepción a su llegada.` : `${tipo.hecho}: ${d.numero}.`);
  }
  async function eliminar() {
    await api.del(`/inventario/documentos/${documento?.id}`);
    onEliminado();
  }

  const contenido = (
    <>
      {!documento && !traspaso && (
        <div className="segmentado tipos-documento" role="group" aria-label="Tipo de documento">
          {TIPOS_SUELTOS.map((t) => (
            <button key={t.valor} type="button" className={cab.tipo === t.valor ? "activo" : ""} aria-pressed={cab.tipo === t.valor} onClick={() => elegirTipo(t.valor)}>{t.nombre}</button>
          ))}
        </div>
      )}
      <div className="rejilla">
        <Campo etiqueta={traspaso ? "Origen" : "Almacén"} id="da_almacen">
          <select id="da_almacen" value={almacenId} onChange={(e) => elegirAlmacen(e.target.value)}>
            {!elegibles.some((a) => a.id === almacenId) && almacenId && <option value={almacenId}>{almacenes.find((a) => a.id === almacenId)?.nombre ?? documento?.almacen ?? "Almacén"}</option>}
            {elegibles.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
          </select>
        </Campo>
        {traspaso && (
          <Campo etiqueta="Destino:" id="da_destino">
            <select id="da_destino" value={destinoId} onChange={(e) => elegirDestino(e.target.value)}>
              <option value="">Sin elegir</option>
              {destinoId && !hacia.some((a) => a.id === destinoId) && <option value={destinoId}>{porNombre(destinoId) ?? documento?.almacenDestino ?? "Almacén"}</option>}
              {hacia.map((a) => <option key={a.id} value={a.id}>{a.id === almacenId ? `${a.nombre}, a otra ubicación` : a.nombre}</option>)}
            </select>
          </Campo>
        )}
        {traspaso && !mismoAlmacen && (
          <Campo etiqueta="Llegada prevista" id="da_llega">
            <select id="da_llega" value={cab.recepcionAparte ? "aparte" : "ya"} onChange={(e) => poner({ recepcionAparte: e.target.value === "aparte" })}>
              <option value="aparte">Con recepción en destino</option>
              <option value="ya">En el momento</option>
            </select>
          </Campo>
        )}
        <Campo etiqueta="Motivo" id="da_motivo">
          <select id="da_motivo" value={motivoId} onChange={(e) => poner({ motivoId: e.target.value })}>
            <option value="">Sin elegir</option>
            {suyos.map((m) => <option key={m.id} value={m.id}>{m.nombre}{m.activo ? "" : " (de baja)"}</option>)}
          </select>
        </Campo>
        <Campo etiqueta="Fecha" id="da_fecha"><input id="da_fecha" type="date" max={hoyIso()} value={cab.fecha} onChange={escribir("fecha")} /></Campo>
        {entrada && (
          <Campo etiqueta="Proveedor" id="da_proveedor">
            <SelectorMaestro id="da_proveedor" valor={cab.proveedorId} opciones={proveedores} onCambio={(v) => poner({ proveedorId: v })} vacioTexto="Sin proveedor" />
          </Campo>
        )}
        {consumo && (
          <>
            <Campo etiqueta="Centro de coste" id="da_centro">
              <select id="da_centro" value={cab.centroCosteId} onChange={escribir("centroCosteId")}>
                <option value="">Según artículo</option>
                {destinos.centros.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
                {cab.centroCosteId && !destinos.centros.some((c) => c.id === cab.centroCosteId) && <option value={cab.centroCosteId}>{documento?.centroCoste ?? "Centro no disponible"}</option>}
              </select>
            </Campo>
            <Campo etiqueta="Proyecto" id="da_proyecto">
              <select id="da_proyecto" value={cab.proyectoId} onChange={escribir("proyectoId")}>
                <option value="">Ninguno</option>
                {destinos.proyectos.map((p) => <option key={p.id} value={p.id}>{p.nombre}</option>)}
                {cab.proyectoId && !destinos.proyectos.some((p) => p.id === cab.proyectoId) && <option value={cab.proyectoId}>{documento?.proyecto ?? "Proyecto cerrado"}</option>}
              </select>
            </Campo>
          </>
        )}
        {traspaso && !mismoAlmacen && (
          <>
            <Campo etiqueta="Transportista" id="da_transportista">
              <SelectorMaestro id="da_transportista" valor={cab.transportistaId} opciones={transportistas.map(({ id, codigo, nombre, activo }) => ({ id, codigo: codigo ?? undefined, nombre, activo }))}
                onCambio={(v) => poner({ transportistaId: v })} vacioTexto="Con medios propios" />
            </Campo>
            <Campo etiqueta="Matrícula" id="da_matricula">
              <input id="da_matricula" className="mono" maxLength={20} list="da_matriculas" value={cab.matricula} onChange={(e) => poner({ matricula: e.target.value })} />
              <datalist id="da_matriculas">{(transportistas.find((t) => t.id === cab.transportistaId)?.vehiculos ?? []).map((v) => <option key={v.matricula} value={v.matricula} />)}</datalist>
            </Campo>
            <Campo etiqueta="Bultos" id="da_bultos"><input id="da_bultos" type="number" min="1" step="1" value={cab.bultos} onChange={(e) => poner({ bultos: e.target.value })} /></Campo>
          </>
        )}
        <Campo etiqueta={tipo.persona} id="da_persona"><input id="da_persona" maxLength={120} value={cab.persona} onChange={escribir("persona")} /></Campo>
        <Campo etiqueta={traspaso ? "Referencia" : "Documento del tercero"} id="da_ref"><input id="da_ref" maxLength={60} value={cab.referencia} onChange={escribir("referencia")} /></Campo>
        <Campo etiqueta="Observaciones" id="da_obs" ancho={6} obligatorio={motivo?.pideExplicacion}><textarea id="da_obs" rows={2} maxLength={1000} value={cab.observaciones} onChange={escribir("observaciones")} /></Campo>
      </div>
      <h3 className="seccion-ficha">Artículos</h3>
      <LineasAlmacen tipo={cab.tipo} almacenId={almacenId} destinoId={traspaso ? destinoId : ""} lineas={escritas} onCambio={setLineas} />
    </>
  );

  return (
    <>
      <Ficha titulo={documento ? `${tipo.nombre} en borrador` : tituloNuevo(cab.tipo)}
        subtitulo={documento && <><span>{lugar(documento)}</span><span>· Creado{masculino(documento.tipo) ? "" : "a"} por {documento.creadoPorNombre ?? "usuario desconocido"} el {fechaHora(documento.creadoEn)}</span><span className="pill warn">Borrador</span></>}
        pestanas={[{ id: "documento", titulo: "Documento", contenido }]} onCerrar={onCerrar}
        textoGuardar="Guardar borrador" onGuardar={() => guardar(false)} principal={{ texto: seEnvia ? "Enviar" : "Registrar", onHacer: () => guardar(true) }}
        acciones={documento && <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar</button>} />
      {eliminando && (
        <Confirmacion titulo="Eliminar el borrador" textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setEliminando(false)}>
          Borrador sin número ni movimientos: se elimina definitivamente.
        </Confirmacion>
      )}
    </>
  );
}
const masculino = (t: TipoDocumento) => t === "Consumo" || t === "Traspaso";
const tituloNuevo = (t: TipoDocumento) => `${masculino(t) ? "Nuevo" : "Nueva"} ${nombreTipoDocumento(t).toLowerCase()}`;
/** Dónde es o, en un traspaso, de dónde a dónde. */
const lugar = (d: DocumentoAlmacen) => (d.almacenDestino ? `${d.almacen} → ${d.almacenDestino}` : d.almacen);

function Vista({ documento: d, puede, onCerrar, onCambio }: { documento: DocumentoAlmacen; puede: boolean; onCerrar: () => void; onCambio: (d: DocumentoAlmacen) => void }) {
  const ir = useIr();
  const toast = useToast();
  const [anulando, setAnulando] = useState(false);
  const [recibiendo, setRecibiendo] = useState(false);
  const tipo = datosTipo(d.tipo);
  const traspaso = d.tipo === "Traspaso";
  const estado = estadoDocumento(d);
  const contado = d.tipo === "Regularizacion";
  const conCentro = d.lineas.some((l) => l.centroCoste);
  const enlace = (texto: ReactNode, ruta: string) => (ir ? <button type="button" className="enlace" onClick={() => ir(ruta)}>{texto}</button> : <>{texto}</>);

  async function anular(motivo: string) {
    const queda = await api.post<DocumentoAlmacen>(`/inventario/documentos/${d.id}/anular`, { motivo });
    toast(`${nombreTipoDocumento(d.tipo)} ${d.numero} anulad${masculino(d.tipo) ? "o" : "a"}: existencias restablecidas.`, "ok");
    setAnulando(false);
    onCambio(queda);
  }
  function recibido(queda: DocumentoAlmacen) {
    toast(queda.estado === "Enviado" ? `Recepción de ${d.numero} registrada. Queda mercancía pendiente de recibir.` : `Traspaso ${d.numero} recibido.`, "ok");
    setRecibiendo(false);
    onCambio(queda);
  }
  const imprimir = () => descargarListado(`/inventario/documentos/${d.id}/pdf`, `${(d.numero ?? "borrador").replace("/", "-")}.pdf`).catch((e: Error) => toast(e.message, "err"));

  const almacen = (id: string, nombre: string) => enlace(nombre, `/almacenes/${id}`);
  const datos: [string, ReactNode][] = traspaso ? [
    ["Fecha", fecha(d.fecha)], ["Origen", almacen(d.almacenId, d.almacen)], ["Destino:", d.almacenDestinoId && almacen(d.almacenDestinoId, d.almacenDestino ?? "Almacén")], ["Motivo", d.motivo],
    ["Transportista", d.transportistaId && enlace(d.transportista ?? "Transportista", `/transportistas/${d.transportistaId}`)], ["Matrícula", d.matricula], ["Bultos", d.bultos], ["Peso", d.peso && `${cantidad(d.peso)} kg`],
    [tipo.persona, d.persona], ["Referencia", d.referencia], ["Valor no recibido", d.importe !== 0 && eur(Math.abs(d.importe))],
  ] : [
    ["Fecha", fecha(d.fecha)], ["Almacén", enlace(d.almacen, `/almacenes/${d.almacenId}`)], ["Motivo", d.motivo],
    ["Proveedor", d.proveedorId && enlace(d.proveedor ?? "Proveedor", `/proveedores/${d.proveedorId}`)], [tipo.persona, d.persona],
    d.recuentoId ? ["Recuento", enlace(d.referencia ?? "Recuento", `/recuentos/${d.recuentoId}`)] : ["Documento del tercero", d.referencia],
    ["Centro de coste", d.centroCoste], ["Proyecto", d.proyecto], [d.importe < 0 ? "Valor de salida" : contado ? "Diferencia de valor" : "Valor de entrada", eur(contado ? d.importe : Math.abs(d.importe))],
  ];
  const lineas = traspaso ? <LineasTraspaso documento={d} enlace={enlace} /> : (
    <div className="tabla-desplazable">
      <table className="tabla-ficha" aria-label="Artículos del documento">
        <thead>
          <tr>
            <th>Artículo</th><th>Lote</th><th>Ubicación</th>
            {contado ? <><th className="num">Existencias teóricas</th><th className="num">Existencias reales</th><th className="num">Diferencia</th></> : <th className="num">{tipo.cantidad}</th>}
            <th className="num">Coste</th><th className="num">Valor</th>
            {conCentro && <th>Centro de coste</th>}
          </tr>
        </thead>
        <tbody>
          {d.lineas.map((l) => (
            <tr key={l.id}>
              <td data-titulo="Artículo">{enlace(l.articulo, `/productos/${l.productoId}?pestana=existencias`)}<span className="dato-menor">{[l.codigo, l.observaciones].filter(Boolean).join(" · ")}</span></td>
              <td data-titulo="Lote"><EnlaceLote codigo={l.lote} loteId={l.loteId} />{l.caducidad && <span className="dato-menor entero">cad. {fecha(l.caducidad)}</span>}</td>
              <td data-titulo="Ubicación" className="mono">{l.ubicacion}</td>
              {contado ? (
                <>
                  <td data-titulo="Existencias teóricas" className="num">{l.habia !== null && cantidadCon(l.habia, l.unidad)}</td>
                  <td data-titulo="Existencias reales" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
                  <td data-titulo="Diferencia" className={l.variacion < 0 ? "num neg" : "num"}>{l.habia === null ? "" : l.variacion === 0 ? "Cuadra" : cantidadCon(l.variacion, l.unidad)}</td>
                </>
              ) : <td data-titulo={tipo.cantidad} className="num">{cantidadCon(l.cantidad, l.unidad)}</td>}
              <td data-titulo="Coste" className="num">{l.costeUnitario !== null && eurPrecio(l.costeUnitario)}</td>
              <td data-titulo="Valor" className="num">{l.costeUnitario !== null && eur(contado ? l.importe : Math.abs(l.importe))}</td>
              {conCentro && <td data-titulo="Centro de coste">{l.centroCoste}</td>}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
  const historia: [string, string | null, string | null][] = [
    ["Empezado", d.creadoEn, d.creadoPorNombre], [d.recepcionAparte ? "Enviado" : "Registrado", d.registradoEn, d.registradoPorNombre],
    ...(d.recepciones ?? []).map((r): [string, string, string | null] => [`Recibido el ${fecha(r.fecha)}`, r.creadoEn, r.usuario]), ["Anulado", d.anuladoEn, d.anuladoPorNombre],
  ];

  return (
    <>
      <Ficha titulo={`${nombreTipoDocumento(d.tipo)} ${d.numero ?? "en borrador"}`} soloLectura onGuardar={() => undefined} onCerrar={onCerrar}
        principal={puede && d.estado === "Enviado" ? { texto: "Recibir", onHacer: () => setRecibiendo(true) } : undefined}
        subtitulo={<><span>{lugar(d)}</span><span>· {fecha(d.fecha)}</span><span>· {d.motivo}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {puede && (d.estado === "Registrado" || d.estado === "Enviado") && <button type="button" className="btn small terciario peligro" onClick={() => setAnulando(true)}>Anular</button>}
            {puede && <button type="button" className="btn small terciario" onClick={() => ir?.(rutaDocumentoNuevo({ tipo: d.tipo, copia: d.id }))}>Duplicar</button>}
            <button type="button" className="btn small secondary" onClick={() => void imprimir()}>Imprimir</button>
          </>
        }
        pestanas={[
          {
            id: "documento", titulo: "Documento",
            contenido: (
              <>
                {d.estado === "Anulado" && <p className="aviso error" role="note">Anulado el {fechaHora(d.anuladoEn)}{d.anuladoPorNombre && ` por ${d.anuladoPorNombre}`}: {d.motivoAnulacion}. Existencias restablecidas.</p>}
                <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>
                {d.observaciones && <p className="observaciones-documento">{d.observaciones}</p>}
                <h3 className="seccion-ficha">Artículos</h3>
                {lineas}
                {d.lineas.some((l) => l.costeEstimado) && d.tipo === "Entrada" && <p className="nota-campo">Las entradas sin coste se valoran al coste vigente del artículo.</p>}
              </>
            ),
          },
          ...(d.recepciones?.length ? [{ id: "recepciones", titulo: "Recepción", contenido: <RecepcionesTraspaso documento={d} /> }] : []),
          {
            id: "historia", titulo: "Usuario",
            contenido: (
              <table className="tabla-ficha" aria-label="Usuario">
                <thead><tr><th>Acción</th><th>Fecha</th><th>Usuario</th></tr></thead>
                <tbody>
                  {historia.filter(([, cuando]) => cuando).map(([que, cuando, quien]) => (
                    <tr key={que}><td data-titulo="Acción">{que}{que === "Anulado" && d.motivoAnulacion && <span className="dato-menor">{d.motivoAnulacion}</span>}</td><td data-titulo="Fecha">{fechaHora(cuando)}</td><td data-titulo="Usuario">{quien}</td></tr>
                  ))}
                </tbody>
              </table>
            ),
          },
        ]} />
      {anulando && (
        <DialogoMotivo titulo={`Anular ${d.numero}`} textoAceptar="Anular" onAceptar={anular} onCancelar={() => setAnulando(false)}>
          Las existencias vuelven a su ubicación y lote{traspaso && ", incluida la baja registrada al recibirlo"}{d.tipo === "Consumo" ? ". Si está contabilizado, se genera el asiento contrario" : ""}. El documento conserva su número.
        </DialogoMotivo>
      )}
      {recibiendo && <RecibirTraspaso documento={d} onRecibido={recibido} onCerrar={() => setRecibiendo(false)} />}
    </>
  );
}
