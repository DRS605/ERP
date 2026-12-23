import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { EnlaceLote } from "../components/EnlaceLote";
import { Campo, Ficha, SelectorMaestro } from "../components/Ficha";
import { LineasAlmacen } from "../components/LineasAlmacen";
import { almacenDePartida, almacenesDeEntrada, leerAlmacenes, textoAlmacen } from "../lib/almacenes";
import { api } from "../lib/cliente";
import {
  cuerpoLineas, datosTipo, ESTADOS_DOCUMENTO, esTipoDocumento, lineaEscrita, lineasCopiadas, lineasDe, lineasPropuestas, motivoVale, nombreTipoDocumento, rutaDocumentoNuevo, TIPOS_DOCUMENTO, useMotivosAlmacen,
  type ArticuloLinea, type DocumentoAlmacen, type LineaEscrita, type PropuestaBaja, type TipoDocumento,
} from "../lib/documentosAlmacen";
import { eur, eurPrecio, fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import type { Almacen, DestinosConsumo } from "../lib/movimientosStock";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import type { Opcion } from "../lib/tipos";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";

interface Props {
  /** El documento que se abre; null para hacer uno nuevo. */
  id: string | null;
  /** De un documento nuevo, lo que ya se sabe: ?tipo=, ?almacenId=, ?baja=caducado, ?loteId=, ?productoId=, ?copia=. */
  consulta: URLSearchParams;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
  /** Guardado o registrado: se abre como ha quedado. */
  onGuardado: (documento: DocumentoAlmacen, mensaje: string) => void;
  onEliminado: () => void;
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
}
const cabeceraVacia = (tipo: TipoDocumento, almacenId: string): Cabecera => ({
  tipo, almacenId, motivoId: "", fecha: hoyIso(), proveedorId: "", referencia: "", persona: "", centroCosteId: "", proyectoId: "", observaciones: "",
});
const cabeceraDe = (d: DocumentoAlmacen): Cabecera => ({
  tipo: d.tipo, almacenId: d.almacenId, motivoId: d.motivoId, fecha: d.fecha, proveedorId: d.proveedorId ?? "", referencia: d.referencia ?? "", persona: d.persona ?? "",
  centroCosteId: d.centroCosteId ?? "", proyectoId: d.proyectoId ?? "", observaciones: d.observaciones ?? "",
});

/** De dónde se parte: un borrador guardado, una copia, lo que hay que dar de baja o nada. */
interface Partida { documento: DocumentoAlmacen | null; cabecera: Cabecera; lineas: LineaEscrita[]; claseMotivo?: "Caducidad" }

/** Un documento de almacén: en borrador se escribe, y registrado o anulado se lee. */
export function FichaDocumentoAlmacen({ id, consulta, onCerrar, onCambio, onGuardado, onEliminado }: Props) {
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
      return { documento: null, cabecera: { ...cabeceraDe(d), fecha: hoyIso(), referencia: "" }, lineas: lineasCopiadas(d) };
    }
    if (q.get("baja") || loteId) {
      const propuestas = await api.get<PropuestaBaja[]>(`/inventario/documentos/propuesta?${new URLSearchParams({ ...(almacenId && { almacenId }), ...(loteId && { loteId }) })}`);
      const p = propuestas?.[0];
      return { documento: null, cabecera: cabeceraVacia("Salida", p?.almacenId ?? almacenId), lineas: p ? lineasPropuestas(p) : [], claseMotivo: loteId ? undefined : "Caducidad" };
    }
    const articulo = productoId ? await api.get<ArticuloLinea>(`/productos/${productoId}`) : null;
    return { documento: null, cabecera: cabeceraVacia(esTipoDocumento(tipo) ? tipo : "Entrada", almacenId), lineas: articulo ? [lineaEscrita({ articulo })] : [] };
  }, [id, pedido]);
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
  const [eliminando, setEliminando] = useState(false);
  const tipo = datosTipo(cab.tipo);
  const entrada = cab.tipo === "Entrada";
  const consumo = cab.tipo === "Consumo";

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

  // En uno bloqueado no entra nada, pero sí se saca, se gasta y se cuenta.
  const elegibles = entrada ? almacenesDeEntrada(almacenes) : almacenes;
  const almacenId = cab.almacenId || almacenDePartida(elegibles);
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

  async function guardar(registrar: boolean) {
    if (!motivoId) throw new Error("Elige el motivo.");
    if (registrar && motivo?.pideExplicacion && !cab.observaciones.trim()) throw new Error(`«${motivo.nombre}» pide una explicación: escríbela en las observaciones.`);
    const cuerpo = {
      tipo: cab.tipo, almacenId, motivoId, fecha: cab.fecha || null, referencia: cab.referencia.trim() || null, persona: cab.persona.trim() || null, observaciones: cab.observaciones.trim() || null,
      proveedorId: (entrada && cab.proveedorId) || null, centroCosteId: (consumo && cab.centroCosteId) || null, proyectoId: (consumo && cab.proyectoId) || null,
      lineas: cuerpoLineas(cab.tipo, escritas), registrar,
    };
    if (registrar && cuerpo.lineas.length === 0) throw new Error("Añade al menos un artículo.");
    const d = documento ? await api.put<DocumentoAlmacen>(`/inventario/documentos/${documento.id}`, cuerpo) : await api.post<DocumentoAlmacen>("/inventario/documentos", cuerpo);
    onGuardado(d, registrar ? `${tipo.hecho}: ${d.numero}.` : "Borrador guardado.");
  }
  async function eliminar() {
    await api.del(`/inventario/documentos/${documento?.id}`);
    onEliminado();
  }

  const contenido = (
    <>
      {!documento && (
        <div className="segmentado tipos-documento" role="group" aria-label="Qué se hace">
          {TIPOS_DOCUMENTO.map((t) => (
            <button key={t.valor} type="button" className={cab.tipo === t.valor ? "activo" : ""} aria-pressed={cab.tipo === t.valor} onClick={() => elegirTipo(t.valor)}>{t.nombre}</button>
          ))}
        </div>
      )}
      <div className="rejilla">
        <Campo etiqueta="Almacén" id="da_almacen">
          <select id="da_almacen" value={almacenId} onChange={(e) => elegirAlmacen(e.target.value)}>
            {!elegibles.some((a) => a.id === almacenId) && almacenId && <option value={almacenId}>{almacenes.find((a) => a.id === almacenId)?.nombre ?? documento?.almacen ?? "Almacén"}</option>}
            {elegibles.map((a) => <option key={a.id} value={a.id}>{textoAlmacen(a)}</option>)}
          </select>
        </Campo>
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
                <option value="">El de cada artículo</option>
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
        <Campo etiqueta={tipo.persona} id="da_persona"><input id="da_persona" maxLength={120} value={cab.persona} onChange={escribir("persona")} /></Campo>
        <Campo etiqueta="Su número o referencia" id="da_ref"><input id="da_ref" maxLength={60} value={cab.referencia} onChange={escribir("referencia")} /></Campo>
        <Campo etiqueta="Observaciones" id="da_obs" ancho={6} obligatorio={motivo?.pideExplicacion}><textarea id="da_obs" rows={2} maxLength={1000} value={cab.observaciones} onChange={escribir("observaciones")} /></Campo>
      </div>
      <h3 className="seccion-ficha">Artículos</h3>
      <LineasAlmacen tipo={cab.tipo} almacenId={almacenId} lineas={escritas} onCambio={setLineas} />
    </>
  );

  return (
    <>
      <Ficha titulo={documento ? `${tipo.nombre} en borrador` : tituloNuevo(cab.tipo)}
        subtitulo={documento && <><span>{documento.almacen}</span><span>· {documento.creadoPorNombre ?? "Alguien"} la empezó el {fechaHora(documento.creadoEn)}</span><span className="pill warn">Borrador</span></>}
        pestanas={[{ id: "documento", titulo: "Documento", contenido }]} onCerrar={onCerrar}
        textoGuardar="Guardar borrador" onGuardar={() => guardar(false)} principal={{ texto: "Registrar", onHacer: () => guardar(true) }}
        acciones={documento && <button type="button" className="btn small terciario peligro" onClick={() => setEliminando(true)}>Eliminar</button>} />
      {eliminando && (
        <Confirmacion titulo="Eliminar el borrador" textoAceptar="Eliminar" peligro onAceptar={eliminar} onCancelar={() => setEliminando(false)}>
          No ha movido nada ni tiene número: se borra del todo.
        </Confirmacion>
      )}
    </>
  );
}
const tituloNuevo = (t: TipoDocumento) => (t === "Consumo" ? "Nuevo consumo interno" : `Nueva ${nombreTipoDocumento(t).toLowerCase()}`);

function Vista({ documento: d, puede, onCerrar, onCambio }: { documento: DocumentoAlmacen; puede: boolean; onCerrar: () => void; onCambio: (d: DocumentoAlmacen) => void }) {
  const ir = useIr();
  const toast = useToast();
  const [anulando, setAnulando] = useState(false);
  const tipo = datosTipo(d.tipo);
  const estado = ESTADOS_DOCUMENTO[d.estado];
  const contado = d.tipo === "Regularizacion";
  const conCentro = d.lineas.some((l) => l.centroCoste);
  const enlace = (texto: ReactNode, ruta: string) => (ir ? <button type="button" className="enlace" onClick={() => ir(ruta)}>{texto}</button> : <>{texto}</>);

  async function anular(motivo: string) {
    const queda = await api.post<DocumentoAlmacen>(`/inventario/documentos/${d.id}/anular`, { motivo });
    toast(`${nombreTipoDocumento(d.tipo)} ${d.numero} anulad${tipo.valor === "Consumo" ? "o" : "a"}: todo ha vuelto a como estaba.`, "ok");
    setAnulando(false);
    onCambio(queda);
  }
  const imprimir = () => descargarListado(`/inventario/documentos/${d.id}/pdf`, `${(d.numero ?? "borrador").replace("/", "-")}.pdf`).catch((e: Error) => toast(e.message, "err"));

  const datos: [string, ReactNode][] = [
    ["Fecha", fecha(d.fecha)], ["Almacén", enlace(d.almacen, `/almacenes/${d.almacenId}`)], ["Motivo", d.motivo],
    ["Proveedor", d.proveedorId && enlace(d.proveedor ?? "Proveedor", `/proveedores/${d.proveedorId}`)], [tipo.persona, d.persona], ["Su número o referencia", d.referencia],
    ["Centro de coste", d.centroCoste], ["Proyecto", d.proyecto], [d.importe < 0 ? "Valor que sale" : contado ? "Diferencia de valor" : "Valor que entra", eur(contado ? d.importe : Math.abs(d.importe))],
  ];
  const lineas = (
    <div className="tabla-desplazable">
      <table className="tabla-ficha" aria-label="Artículos del documento">
        <thead>
          <tr>
            <th>Artículo</th><th>Lote</th><th>Ubicación</th>
            {contado ? <><th className="num">Había</th><th className="num">Hay de verdad</th><th className="num">Diferencia</th></> : <th className="num">{tipo.cantidad}</th>}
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
                  <td data-titulo="Había" className="num">{l.habia !== null && cantidadCon(l.habia, l.unidad)}</td>
                  <td data-titulo="Hay de verdad" className="num">{cantidadCon(l.cantidad, l.unidad)}</td>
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
  const historia: [string, string | null, string | null][] = [["Empezado", d.creadoEn, d.creadoPorNombre], ["Registrado", d.registradoEn, d.registradoPorNombre], ["Anulado", d.anuladoEn, d.anuladoPorNombre]];

  return (
    <>
      <Ficha titulo={`${nombreTipoDocumento(d.tipo)} ${d.numero ?? "en borrador"}`} soloLectura onGuardar={() => undefined} onCerrar={onCerrar}
        subtitulo={<><span>{d.almacen}</span><span>· {fecha(d.fecha)}</span><span>· {d.motivo}</span><span className={`pill ${estado.clase}`}>{estado.nombre}</span></>}
        acciones={
          <>
            {puede && d.estado === "Registrado" && <button type="button" className="btn small terciario peligro" onClick={() => setAnulando(true)}>Anular</button>}
            {puede && <button type="button" className="btn small terciario" onClick={() => ir?.(rutaDocumentoNuevo({ tipo: d.tipo, copia: d.id }))}>Hacer otro igual</button>}
            <button type="button" className="btn small secondary" onClick={() => void imprimir()}>Imprimir</button>
          </>
        }
        pestanas={[
          {
            id: "documento", titulo: "Documento",
            contenido: (
              <>
                {d.estado === "Anulado" && <p className="aviso error" role="note">Anulado el {fechaHora(d.anuladoEn)}{d.anuladoPorNombre && ` por ${d.anuladoPorNombre}`}: {d.motivoAnulacion}. Lo que movió ha vuelto a su sitio.</p>}
                <dl className="datos-lote sin-raya">{datos.filter(([, v]) => v).map(([t, v]) => <div key={t}><dt>{t}</dt><dd>{v}</dd></div>)}</dl>
                {d.observaciones && <p className="observaciones-documento">{d.observaciones}</p>}
                <h3 className="seccion-ficha">Artículos</h3>
                {lineas}
                {d.lineas.some((l) => l.costeEstimado) && d.tipo === "Entrada" && <p className="nota-campo">Lo que entró sin decir su coste está al que tenía el artículo.</p>}
              </>
            ),
          },
          {
            id: "historia", titulo: "Quién lo ha hecho",
            contenido: (
              <table className="tabla-ficha" aria-label="Quién lo ha hecho">
                <thead><tr><th>Qué</th><th>Cuándo</th><th>Quién</th></tr></thead>
                <tbody>
                  {historia.filter(([, cuando]) => cuando).map(([que, cuando, quien]) => (
                    <tr key={que}><td data-titulo="Qué">{que}{que === "Anulado" && d.motivoAnulacion && <span className="dato-menor">{d.motivoAnulacion}</span>}</td><td data-titulo="Cuándo">{fechaHora(cuando)}</td><td data-titulo="Quién">{quien}</td></tr>
                  ))}
                </tbody>
              </table>
            ),
          },
        ]} />
      {anulando && (
        <DialogoMotivo titulo={`Anular ${d.numero}`} textoAceptar="Anular" onAceptar={anular} onCancelar={() => setAnulando(false)}>
          Todo lo que movió vuelve a su sitio y a su lote{d.tipo === "Consumo" ? ", y si estaba contabilizado se hace el asiento contrario" : ""}. El documento conserva su número.
        </DialogoMotivo>
      )}
    </>
  );
}
