import { useEffect, useMemo, useState, type ReactNode } from "react";
import { AvisoAprobacion, pestanaAprobacion } from "../components/Aprobacion";
import { SelectorCentroCoste } from "../components/CentroCoste";
import { DialogoMotivo } from "../components/DialogoMotivo";
import { DatosDocumento } from "../components/DocumentoLeido";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { LineasSolicitadas, LineasSolicitud } from "../components/LineasSolicitud";
import { Modal } from "../components/Modal";
import { useCampoSerie } from "../components/SelectorSerie";
import { SolicitadoPorPedir } from "../components/SolicitadoPorPedir";
import { useAprobaciones } from "../lib/aprobaciones";
import { api } from "../lib/cliente";
import { fecha, fechaHora } from "../lib/format";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import {
  copiaDeSolicitud, cuerpoSolicitud, faltaEnSolicitud, formularioDeSolicitud, gestionaCompras, puedeSolicitar, resultadoDeEnviar, SITUACIONES_SOLICITUD, solicitudVacia, useOpcionesDeSolicitud,
  type FormularioSolicitud, type LineaPorPedir, type LineaSolicitud, type LineaSolicitudEscrita, type SolicitudCompra,
} from "../lib/solicitudesCompra";
import { useToast } from "../lib/toast";

type Lineas = (cambio: (antes: LineaSolicitudEscrita[]) => LineaSolicitudEscrita[]) => void;
type Poner = (cambio: Partial<FormularioSolicitud>) => void;

/** La cabecera: quién lo pide, para cuándo, para qué y dónde se entrega. */
function Cabecera({ form, poner, de, serie }: { form: FormularioSolicitud; poner: Poner; de?: SolicitudCompra; serie?: ReactNode }) {
  const { centros, almacenes } = useOpcionesDeSolicitud(true);
  return (
    <div className="rejilla">
      {!de && <Campo etiqueta="Fecha" id="sc_fecha"><input id="sc_fecha" type="date" max={hoyIso()} value={form.fecha} onChange={(e) => poner({ fecha: e.target.value })} /></Campo>}
      <Campo etiqueta="Fecha necesaria" id="sc_necesaria"><input id="sc_necesaria" type="date" min={form.fecha} value={form.fechaNecesaria} onChange={(e) => poner({ fechaNecesaria: e.target.value })} /></Campo>
      <div className="campo ancho-2">
        <label id="sc_prioridad">Prioridad</label>
        <div className="segmentado" role="group" aria-labelledby="sc_prioridad">
          <button type="button" className={form.urgente ? "" : "activo"} aria-pressed={!form.urgente} onClick={() => poner({ urgente: false })}>Normal</button>
          <button type="button" className={form.urgente ? "activo" : ""} aria-pressed={form.urgente} onClick={() => poner({ urgente: true })}>Urgente</button>
        </div>
      </div>
      {(centros.length > 0 || form.centroCosteId) && (
        <Campo etiqueta="Centro de coste" id="sc_centro">
          <SelectorCentroCoste id="sc_centro" centros={centros.map((c) => ({ ...c, activo: true }))} valor={form.centroCosteId} onCambio={(x) => poner({ centroCosteId: x })} vacio="Sin asignar" actual={de?.centroCoste} />
        </Campo>
      )}
      {(almacenes.length > 1 || form.almacenId) && (
        <Campo etiqueta="Almacén de entrega" id="sc_almacen">
          <SelectorMaestro id="sc_almacen" valor={form.almacenId} onCambio={(x) => poner({ almacenId: x })}
            opciones={de?.almacenId && !almacenes.some((a) => a.id === de.almacenId) ? [...almacenes, { id: de.almacenId, nombre: de.almacenNombre ?? "" }] : almacenes} />
        </Campo>
      )}
      {serie}
      <Campo etiqueta="Justificación" id="sc_justificacion" ancho={6}><input id="sc_justificacion" maxLength={500} value={form.justificacion} onChange={(e) => poner({ justificacion: e.target.value })} /></Campo>
    </div>
  );
}
const Notas = ({ form, poner }: { form: FormularioSolicitud; poner: Poner }) => (
  <div className="rejilla"><Campo etiqueta="Notas" id="sc_notas" ancho={6}><textarea id="sc_notas" rows={6} maxLength={1000} value={form.notas} onChange={(e) => poner({ notas: e.target.value })} /></Campo></div>
);

function useFormulario(inicial: () => FormularioSolicitud) {
  const [form, setForm] = useState<FormularioSolicitud>(inicial);
  const poner: Poner = (cambio) => setForm((f) => ({ ...f, ...cambio }));
  const setLineas: Lineas = (cambio) => setForm((f) => ({ ...f, lineas: cambio(f.lineas) }));
  return { form, setForm, poner, setLineas };
}
const comprobada = (form: FormularioSolicitud) => {
  const falta = faltaEnSolicitud(form);
  if (falta) throw new ErrorFicha(falta, "solicitud");
  return cuerpoSolicitud(form);
};

/** Una solicitud nueva: qué hace falta, para cuándo y para qué. Con ?copia= se repite otra. */
export function NuevaSolicitudCompra({ consulta, onHecha, onCerrar }: { consulta: URLSearchParams; onHecha: (s: SolicitudCompra) => void; onCerrar: () => void }) {
  const { form, setForm, poner, setLineas } = useFormulario(() => solicitudVacia(hoyIso()));
  const [error, setError] = useState("");
  const [copiada, setCopiada] = useState("");
  const numeracion = useCampoSerie("sc_serie", "SolicitudCompra", { centroId: form.centroCosteId });
  useEffect(() => {
    const copia = consulta.get("copia");
    if (!copia) return;
    api.get<SolicitudCompra>(`/compras/solicitudes/${copia}`).then((s) => { setForm(copiaDeSolicitud(s, hoyIso())); setCopiada(s.numero); }).catch((e: Error) => setError(e.message));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);
  const guardar = async (enviar: boolean) => onHecha(await api.post<SolicitudCompra>("/compras/solicitudes", { ...comprobada(form), serie: numeracion.serie, enviar }));
  return (
    <Ficha titulo="Nueva solicitud de compra" sigueAbierta textoGuardar="Guardar en borrador" onCerrar={onCerrar} onGuardar={() => guardar(false)} principal={{ texto: "Enviar solicitud", onHacer: () => guardar(true) }}
      subtitulo={<span>{sesion.usuario?.nombre}</span>}
      pestanas={[
        {
          id: "solicitud", titulo: "Solicitud",
          contenido: (
            <>
              {error && <p className="aviso error" role="alert">{error}</p>}
              <Cabecera form={form} poner={poner} serie={numeracion.campo} />
              <h3 className="seccion-ficha">Líneas</h3>
              {copiada && <p className="aviso" role="note">Copia de la {copiada}, con precios actuales.</p>}
              <LineasSolicitud lineas={form.lineas} onCambio={setLineas} fecha={form.fecha} />
            </>
          ),
        },
        { id: "notas", titulo: "Notas", contenido: <Notas form={form} poner={poner} /> },
      ]} />
  );
}

interface Props {
  id: string;
  onCerrar: () => void;
  /** Ha cambiado sin cerrarse: la lista se refresca. */
  onCambio: () => void;
  onRepetir: (id: string) => void;
}

/** Una solicitud de compra: lo que se necesita, quién la aprueba y en qué pedidos está. En borrador o rechazada se puede cambiar entera. */
export function FichaSolicitudCompra({ id, onCerrar, onCambio, onRepetir }: Props) {
  const [solicitud, setSolicitud] = useState<SolicitudCompra | null>(null);
  const [error, setError] = useState("");
  useEffect(() => {
    let vigente = true;
    api.get<SolicitudCompra>(`/compras/solicitudes/${id}`).then((s) => vigente && setSolicitud(s)).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [id]);
  if (!solicitud) {
    const espera = error ? <p className="aviso error" role="alert">{error}</p> : <p className="vacio-ficha">Cargando…</p>;
    return <Ficha titulo="Solicitud de compra" pestanas={[{ id: "solicitud", titulo: "Solicitud", contenido: espera }]} onGuardar={() => undefined} onCerrar={onCerrar} soloLectura />;
  }
  return <Abierta solicitud={solicitud} onCerrar={onCerrar} onRepetir={() => onRepetir(id)} onCambio={(s) => { setSolicitud(s); onCambio(); }} />;
}

type Dialogo = "rechazar" | "anular" | "cerrar" | "pedir" | LineaSolicitud;
const escrita = (f: FormularioSolicitud) => JSON.stringify(cuerpoSolicitud(f));

function Abierta({ solicitud: s, onCerrar, onCambio, onRepetir }: { solicitud: SolicitudCompra; onCerrar: () => void; onCambio: (cambiada: SolicitudCompra) => void; onRepetir: () => void }) {
  const toast = useToast();
  const ir = useIr();
  const gestiona = gestionaCompras();
  const edita = puedeSolicitar() && (s.situacion === "Borrador" || s.situacion === "Rechazada");
  const { form, setForm, poner, setLineas } = useFormulario(() => formularioDeSolicitud(s));
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const aprobaciones = useAprobaciones("SolicitudCompra", s.id, s);
  useEffect(() => setForm(formularioDeSolicitud(s)), [s, setForm]);
  const guardada = useMemo(() => escrita(formularioDeSolicitud(s)), [s]);
  const cambiada = edita && escrita(form) !== guardada;

  const aprobada = ["PorPedir", "PedidaParcial", "Pedida", "Cerrada"].includes(s.situacion);
  const conPedidos = s.lineas.some((l) => l.pedida > 0);
  const pendiente = s.situacion === "PendienteAprobacion";
  // Si alguien la ha de firmar, se aprueba con su firma; si no, la aprueba quien gestiona las compras.
  const conFirmas = aprobaciones.some((a) => a.estado === "Pendiente");
  const puede = puedeSolicitar();

  const guardar = async (enviar: boolean) => {
    const cambio = await api.put<SolicitudCompra>(`/compras/solicitudes/${s.id}`, { ...comprobada(form), enviar });
    onCambio(cambio);
    toast(enviar ? resultadoDeEnviar(cambio) : "Solicitud guardada.", "ok");
  };
  const hacer = (que: "aprobar" | "rechazar" | "borrador" | "anular" | "cerrar" | "reabrir", mensaje: string) => async (cuerpo: object = {}) => {
    onCambio(await api.post<SolicitudCompra>(`/compras/solicitudes/${s.id}/${que}`, cuerpo));
    setDialogo(null);
    toast(mensaje, "ok");
  };
  const releer = async () => onCambio(await api.get<SolicitudCompra>(`/compras/solicitudes/${s.id}`));
  const avisando = (accion: () => Promise<unknown>) => () => void accion().catch((e: Error) => toast(e.message, "err"));
  const imprimir = async () => {
    if (cambiada) await guardar(false);
    await descargarListado(`/compras/solicitudes/${s.id}/pdf`, `Solicitud-${s.numero.replace(/\//g, "-")}.pdf`);
  };

  const situacion = SITUACIONES_SOLICITUD[s.situacion];
  const decision = s.decididaPor && s.decididaEn && `${s.decididaPor} · ${fechaHora(s.decididaEn)}`;
  const datos: [string, ReactNode][] = [
    ["Solicitante", s.solicitante], ["Fecha", fecha(s.fecha)],
    ...(edita ? [] : [
      ["Fecha necesaria", s.fechaNecesaria && fecha(s.fechaNecesaria)], ["Prioridad", s.urgente && "Urgente"], ["Centro de coste", s.centroCoste], ["Almacén de entrega", s.almacenNombre], ["Justificación", s.justificacion],
    ] as [string, ReactNode][]),
    ["Aprobada por", aprobada && decision],
  ];
  const abierta: LineaPorPedir[] = s.lineas.filter((l) => l.pendiente > 0).map((l) => ({
    lineaId: l.id, solicitudId: s.id, solicitud: s.numero, fecha: s.fecha, solicitante: s.solicitante, urgente: s.urgente, centroCosteId: s.centroCosteId, centroCoste: s.centroCoste, almacenNombre: s.almacenNombre,
    productoId: l.productoId, descripcion: l.descripcion, unidad: l.unidad, cantidad: l.cantidad, pendiente: l.pendiente, precioEstimado: l.precioEstimado, proveedorId: l.proveedorId, proveedorTexto: l.proveedorTexto,
    fechaNecesaria: l.fechaNecesaria ?? s.fechaNecesaria,
  }));
  const deLinea = dialogo !== null && typeof dialogo === "object" ? dialogo : null;

  return (
    <>
      <Ficha titulo={`Solicitud ${s.numero}`} sigueAbierta soloLectura={!edita} onCerrar={onCerrar} onGuardar={() => guardar(false)}
        principal={edita ? { texto: "Enviar solicitud", onHacer: () => guardar(true) } : pendiente && gestiona && !conFirmas ? { texto: "Aprobar", onHacer: () => hacer("aprobar", `Solicitud ${s.numero} aprobada.`)() }
          : gestiona && abierta.length > 0 ? { texto: "Crear pedidos", onHacer: () => setDialogo("pedir") } : undefined}
        subtitulo={<><span>{s.solicitante}</span><span>· {fecha(s.fecha)}</span><span className={`pill ${situacion?.clase ?? ""}`}>{situacion?.nombre ?? s.situacion}</span>{s.urgente && <span className="pill err">Urgente</span>}</>}
        acciones={
          <>
            {puede && s.situacion !== "Anulada" && !conPedidos && <button type="button" className="btn small terciario peligro" onClick={() => setDialogo("anular")}>Anular</button>}
            {puede && (pendiente || (aprobada && !conPedidos)) && <button type="button" className="btn small terciario" onClick={avisando(() => hacer("borrador", "Solicitud en borrador.")())}>Modificar</button>}
            {pendiente && gestiona && !conFirmas && <button type="button" className="btn small secondary" onClick={() => setDialogo("rechazar")}>Rechazar</button>}
            {puede && abierta.length > 0 && conPedidos && <button type="button" className="btn small terciario" onClick={() => setDialogo("cerrar")}>Cerrar pendiente</button>}
            {gestiona && ir && abierta.length > 0 && <button type="button" className="btn small terciario" onClick={() => ir(`/pedidos-compra/nuevo?solicitud=${s.id}`)}>Nuevo pedido</button>}
            {gestiona && ir && abierta.length > 0 && <button type="button" className="btn small terciario" onClick={() => ir(`/peticiones-oferta/nuevo?solicitud=${s.id}`)}>Pedir ofertas</button>}
            {puede && <button type="button" className="btn small terciario" onClick={onRepetir}>Repetir</button>}
            <button type="button" className="btn small secondary" onClick={avisando(imprimir)}>Imprimir</button>
          </>
        }
        pestanas={[
          {
            id: "solicitud", titulo: "Solicitud",
            contenido: (
              <>
                {s.situacion === "Rechazada" && <p className="aviso error" role="note">Rechazada por {decision}: {s.motivoDecision}.</p>}
                {s.situacion === "Anulada" && <p className="aviso error" role="note">Anulada por {decision}: {s.motivoDecision}.</p>}
                {pendiente && (conFirmas ? <AvisoAprobacion solicitudes={aprobaciones} onResuelta={() => void releer()}>Pendiente de aprobación.</AvisoAprobacion>
                  : !gestiona && <p className="aviso" role="note">Pendiente de aprobación por el departamento de compras.</p>)}
                <DatosDocumento datos={datos} />
                {edita && <Cabecera form={form} poner={poner} de={s} />}
                <h3 className="seccion-ficha">Líneas</h3>
                {edita ? <LineasSolicitud lineas={form.lineas} onCambio={setLineas} fecha={s.fecha} />
                  : <LineasSolicitadas lineas={s.lineas} total={s.total} aprobada={aprobada} onCerrar={puede ? setDialogo : undefined} onReabrir={puede ? (l) => avisando(() => hacer("reabrir", "Línea abierta de nuevo.")({ lineaIds: [l.id] }))() : undefined} />}
              </>
            ),
          },
          { id: "notas", titulo: "Notas", contenido: edita ? <Notas form={form} poner={poner} /> : s.notas ? <p className="observaciones-documento">{s.notas}</p> : <p className="vacio-ficha">Sin notas.</p> },
          ...pestanaAprobacion(aprobaciones),
        ]} />
      {dialogo === "rechazar" && (
        <DialogoMotivo titulo={`Rechazar ${s.numero}`} textoAceptar="Rechazar" onAceptar={(motivo) => hacer("rechazar", "Solicitud rechazada.")({ motivo })} onCancelar={() => setDialogo(null)}>{s.solicitante} puede corregirla y volver a enviarla.</DialogoMotivo>
      )}
      {dialogo === "anular" && (
        <DialogoMotivo titulo={`Anular ${s.numero}`} textoAceptar="Anular" onAceptar={(motivo) => hacer("anular", "Solicitud anulada.")({ motivo })} onCancelar={() => setDialogo(null)}>La solicitud conserva su número.</DialogoMotivo>
      )}
      {(dialogo === "cerrar" || deLinea) && (
        <DialogoMotivo titulo={deLinea ? `Cerrar «${deLinea.descripcion}»` : `Cerrar el pendiente de ${s.numero}`} textoAceptar="Cerrar pendiente" onCancelar={() => setDialogo(null)}
          onAceptar={(motivo) => hacer("cerrar", "Pendiente cerrado.")({ motivo, lineaIds: deLinea ? [deLinea.id] : null })}>La cantidad pendiente deja de estar por pedir. Se puede reabrir.</DialogoMotivo>
      )}
      {dialogo === "pedir" && (
        <Modal titulo={`Crear pedidos de ${s.numero}`} ancho={1080} onCerrar={() => setDialogo(null)}>
          <SolicitadoPorPedir lineas={abierta} todas onHechos={() => { setDialogo(null); void releer(); }} />
        </Modal>
      )}
    </>
  );
}
