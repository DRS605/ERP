import { Enlace } from "../components/Enlace";
import { useEffect, useMemo, useState } from "react";
import { TrazaDocumento } from "../components/TrazaDocumento";
import { api } from "../lib/cliente";
import { ApiError } from "../lib/api";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { Confirmacion } from "../components/BajaTercero";
import { fecha } from "../lib/format";
import { avisosTransporteAdr, MercanciasCarta } from "../components/MercanciasCarta";
import { DecaCarta } from "../components/DecaCarta";
import { EXENCIONES, type ExencionDeca } from "../lib/deca";
import {
  cuerpoCarta, descargarCarta, domicilio, ErrorCarta, formularioDe, formularioVacio, haCambiado, MODALIDADES,
  nombreModalidad, pestanaCarta, PORTES, resumenAdr,
  type CartaPorte, type FormularioCarta, type ModalidadTransporte, type PropuestaCarta,
} from "../lib/cartasPorte";
import { useIr } from "../lib/ruta";
import { dentroDeMarco } from "../lib/marco";
import { nombreTipoVehiculo, normalizarMatricula, type Transportista, type VehiculoTransportista } from "../lib/transportistas";
import type { Cliente, CondicionPortes } from "../lib/tipos";

interface Props {
  /** La carta a abrir; null para hacer una nueva. */
  cartaId: string | null;
  /** En una carta nueva, el albarán de venta del que sale. */
  albaranId?: string;
  onCerrar: () => void;
  /** Guardada: la ficha se cierra; el mensaje para el usuario. */
  onGuardado: (mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (anulada): hay que refrescar la lista. */
  onCambio: () => void;
  pestana?: string;
}

interface EmpresaActual {
  razonSocial: string;
  nif: string;
  calle?: string | null;
  codigoPostal?: string | null;
  poblacion?: string | null;
  provincia?: string | null;
  pais?: string | null;
}

interface DireccionEnvio {
  uso: string;
  calle: string | null;
  codigoPostal: string | null;
  poblacion: string | null;
  provincia: string | null;
  pais: string | null;
  predeterminada: boolean;
}

const OTRO = "__otro";
const esRemolque = (v: VehiculoTransportista) => v.tipo === "Semirremolque" || v.tipo === "Remolque";
const MODALIDAD_DE_TIPO: Record<Transportista["tipo"], ModalidadTransporte> = { Agencia: "Agencia", Carretera: "Carretera", Propio: "MediosPropios" };

/** Lo que un transportista deja puesto si solo tiene un vehículo, un remolque (con tractora) o un conductor en uso. */
function flotaUnica(t: Transportista) {
  const solo = <T,>(l: T[]) => (l.length === 1 ? l[0] : undefined);
  const vehiculo = solo(t.vehiculos.filter((x) => x.activo && !esRemolque(x)));
  return {
    vehiculo,
    remolque: vehiculo?.tipo === "Tractora" ? solo(t.vehiculos.filter((x) => x.activo && esRemolque(x))) : undefined,
    conductor: solo(t.conductores.filter((x) => x.activo)),
  };
}

/** Lo que sale de España lleva la carta internacional (CMR) y no necesita el DeCA. */
const exencionPara = (pais: string | null | undefined): ExencionDeca => (["", "ES"].includes((pais ?? "").trim().toUpperCase()) ? "Ninguna" : "Internacional");

/** Clase, marca y modelo y si es frigorífico, como en la carta: «Cabeza tractora · Volvo FH 500 · frigorífico». */
const describir = (v: VehiculoTransportista) =>
  [nombreTipoVehiculo(v.tipo), v.marcaModelo, v.refrigerado && !/frigor/i.test(v.marcaModelo ?? "") ? "frigorífico" : null].filter(Boolean).join(" · ");

/**
 * Ficha de una carta de porte (documento de control del transporte por carretera): fechas, destinatario y ruta;
 * transportista, vehículo, semirremolque y conductor, elegidos de la ficha del transportista o escritos; mercancías con
 * lote y embalaje; notas. Puede salir de un albarán de venta, con todo lo que él ya sabe. Avisa de los datos que le faltan al
 * documento de control, emite el electrónico (DeCA) y, si después cambia algo, pide el motivo. Se imprime y se anula con motivo.
 */
export function FichaCartaPorte({ cartaId, albaranId, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [carta, setCarta] = useState<CartaPorte | null>(null);
  const [cargando, setCargando] = useState(!!cartaId || !!albaranId);
  const [albaran, setAlbaran] = useState<{ numero: string; yaEmitidas: PropuestaCarta["yaEmitidas"] } | null>(null);
  const navegar = useIr();
  const ir = dentroDeMarco() ? undefined : navegar;
  const [errorCarga, setErrorCarga] = useState("");
  const [form, setForm] = useState<FormularioCarta>(() => formularioVacio());
  const [clientes, setClientes] = useState<Cliente[]>([]);
  const [transportistas, setTransportistas] = useState<Transportista[]>([]);
  const [empresa, setEmpresa] = useState<EmpresaActual | null>(null);
  const [manual, setManual] = useState({ vehiculo: false, remolque: false, conductor: false });
  const [anulando, setAnulando] = useState(false);
  const [motivo, setMotivo] = useState("");
  const [imprimiendo, setImprimiendo] = useState(false);
  const [avisoImprimir, setAvisoImprimir] = useState<string | null>(null);
  // Con el DeCA emitido, un cambio que se lee en él se guarda con su motivo.
  const [cambio, setCambio] = useState<{ mensaje: string; enviar: (motivo: string) => Promise<void>; cancelar: () => void } | null>(null);

  useEffect(() => {
    if (!cartaId) return;
    api.get<CartaPorte>(`/cartas-porte/${cartaId}`)
      .then((c) => {
        if (!c) return setErrorCarga("La carta de porte no existe.");
        setCarta(c);
        setForm(formularioDe(c));
      })
      .catch((e: Error) => setErrorCarga(e.message || "No se pudo abrir la carta de porte."))
      .finally(() => setCargando(false));
  }, [cartaId]);
  useEffect(() => {
    const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => r ?? []).catch(() => [] as T[]);
    lista<Cliente>("/clientes").then(setClientes);
    const flotas = lista<Transportista>("/transportistas");
    flotas.then(setTransportistas);
    api.get<EmpresaActual>("/empresas/actual").then((e) => setEmpresa(e ?? null)).catch(() => setEmpresa(null));
    if (cartaId || !albaranId) return;
    api.get<PropuestaCarta>(`/cartas-porte/propuesta?albaranId=${albaranId}`)
      .then(async (p) => {
        if (!p) return setErrorCarga("El albarán no existe.");
        const f = formularioDe(p.carta);
        const suyo = (await flotas).find((t) => t.id === f.transportistaId);
        const { vehiculo: v, remolque: r, conductor: c } = suyo ? flotaUnica(suyo) : {};
        const conVehiculo = f.matricula ? {} : { matricula: v?.matricula ?? "", matriculaRemolque: f.matriculaRemolque || (r?.matricula ?? "") };
        const conConductor = f.conductorNombre || !c ? {} : { conductorNombre: c.nombre, conductorDocumento: c.documento ?? "", conductorAdrHasta: c.adrHasta ?? "" };
        setForm({ ...f, ...conVehiculo, ...conConductor });
        setAlbaran({ numero: p.carta.albaranNumero ?? "", yaEmitidas: p.yaEmitidas });
      })
      .catch((e: Error) => setErrorCarga(e.message || "No se pudo leer el albarán."))
      .finally(() => setCargando(false));
  }, [cartaId, albaranId]);
  // En una carta nueva, el origen es el domicilio de la empresa (se puede cambiar por el almacén de carga).
  useEffect(() => {
    if (cartaId || !empresa) return;
    setForm((f) => (f.lugarOrigen ? f : { ...f, lugarOrigen: domicilio(empresa) }));
  }, [cartaId, empresa]);

  const anulada = carta?.estado === "Anulada";
  const set = <K extends keyof FormularioCarta>(campo: K, valor: FormularioCarta[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const transportista = useMemo(() => transportistas.find((t) => t.id === form.transportistaId) ?? null, [transportistas, form.transportistaId]);
  const flota = transportista?.vehiculos ?? [];
  const deEsta = (v: { activo: boolean }, enCarta: boolean) => v.activo || enCarta;
  const motrices = flota.filter((v) => !esRemolque(v) && deEsta(v, v.matricula === normalizarMatricula(form.matricula)));
  const remolques = flota.filter((v) => esRemolque(v) && deEsta(v, v.matricula === normalizarMatricula(form.matriculaRemolque)));
  const conductores = (transportista?.conductores ?? []).filter((c) => deEsta(c, c.nombre === form.conductorNombre));

  // Lo que está elegido de la flota: por id o, en una carta guardada, por la matrícula o el nombre que lleva.
  const vehiculo = flota.find((v) => v.id === form.vehiculoId) ?? (form.vehiculoId ? undefined : motrices.find((v) => v.matricula === normalizarMatricula(form.matricula)));
  const remolque = flota.find((v) => v.id === form.remolqueId) ?? (form.remolqueId ? undefined : remolques.find((v) => v.matricula === normalizarMatricula(form.matriculaRemolque)));
  const conductor = conductores.find((c) => c.id === form.conductorId) ?? (form.conductorId ? undefined : conductores.find((c) => c.nombre === form.conductorNombre));
  const valorSelector = (elegido: { id: string } | undefined, escrito: string, aMano: boolean) => (aMano ? OTRO : elegido ? elegido.id : escrito.trim() ? OTRO : "");

  async function elegirCliente(id: string) {
    const cliente = clientes.find((c) => c.id === id);
    if (!cliente) {
      setForm((f) => ({ ...f, destinatarioClienteId: "", destinatarioNombre: "", destinatarioNif: "", destinatarioDomicilio: "" }));
      return;
    }
    const fiscal = domicilio(cliente);
    setForm((f) => ({
      ...f,
      destinatarioClienteId: cliente.id,
      destinatarioNombre: cliente.nombre,
      destinatarioNif: cliente.nifFiscal ?? "",
      destinatarioDomicilio: fiscal,
      lugarDestino: fiscal,
      exencionDeca: carta ? f.exencionDeca : exencionPara(cliente.pais),
      portes: (cliente.portes as CondicionPortes | undefined) ?? f.portes,
    }));
    // En una carta nueva se propone su transportista habitual.
    const habitual = transportistas.find((t) => t.id === cliente.transportistaHabitualId && t.activo);
    if (!carta && habitual && !form.transportistaId) elegirTransportista(habitual.id);
    // El destino es su dirección de envío, si tiene.
    if (cliente.sujetoId) {
      const direcciones = await api.get<DireccionEnvio[]>(`/sujetos/${cliente.sujetoId}/direcciones`).catch(() => [] as DireccionEnvio[]);
      const envio = (direcciones ?? []).filter((d) => d.uso === "Envio").sort((a, b) => Number(b.predeterminada) - Number(a.predeterminada))[0];
      if (envio && domicilio(envio))
        setForm((f) => (f.destinatarioClienteId === cliente.id ? { ...f, lugarDestino: domicilio(envio), exencionDeca: carta ? f.exencionDeca : exencionPara(envio.pais) } : f));
    }
  }

  function elegirTransportista(id: string) {
    const t = transportistas.find((x) => x.id === id);
    setManual({ vehiculo: false, remolque: false, conductor: false });
    if (!t) {
      setForm((f) => ({
        ...f, transportistaId: "", transportistaNombre: "", transportistaNif: "", transportistaDomicilio: "", transportistaAutorizacion: "",
        vehiculoId: "", matricula: "", remolqueId: "", matriculaRemolque: "", conductorId: "", conductorNombre: "", conductorDocumento: "", conductorAdrHasta: "",
      }));
      return;
    }
    const { vehiculo: v, remolque: r, conductor: c } = flotaUnica(t);
    setForm((f) => ({
      ...f,
      transportistaId: t.id, modalidad: MODALIDAD_DE_TIPO[t.tipo], transportistaNombre: t.nombre, transportistaNif: t.nifFiscal ?? "",
      transportistaDomicilio: domicilio(t), transportistaAutorizacion: t.autorizacion ?? "",
      vehiculoId: v?.id ?? "", matricula: v?.matricula ?? "", remolqueId: r?.id ?? "", matriculaRemolque: r?.matricula ?? "",
      conductorId: c?.id ?? "", conductorNombre: c?.nombre ?? "", conductorDocumento: c?.documento ?? "", conductorAdrHasta: c?.adrHasta ?? "",
    }));
  }

  function elegirDeFlota(que: "vehiculo" | "remolque", valor: string) {
    const v = flota.find((x) => x.id === valor);
    setManual((m) => ({ ...m, [que]: valor === OTRO }));
    if (que === "vehiculo") setForm((f) => ({ ...f, vehiculoId: v?.id ?? "", matricula: v?.matricula ?? (valor === OTRO && !vehiculo ? f.matricula : "") }));
    else setForm((f) => ({ ...f, remolqueId: v?.id ?? "", matriculaRemolque: v?.matricula ?? (valor === OTRO && !remolque ? f.matriculaRemolque : "") }));
  }

  function elegirConductor(valor: string) {
    const c = conductores.find((x) => x.id === valor);
    setManual((m) => ({ ...m, conductor: valor === OTRO }));
    setForm((f) => ({
      ...f,
      conductorId: c?.id ?? "",
      conductorNombre: c?.nombre ?? (valor === OTRO && !conductor ? f.conductorNombre : ""),
      conductorDocumento: c?.documento ?? (valor === OTRO && !conductor ? f.conductorDocumento : ""),
      conductorAdrHasta: c?.adrHasta ?? (valor === OTRO && !conductor ? f.conductorAdrHasta : ""),
    }));
  }

  // Con una tractora, lo que carga es el semirremolque; un camión con remolque carga en los dos.
  const queCargan = [vehiculo?.tipo === "Tractora" ? undefined : vehiculo, remolque].filter((v) => v !== undefined);
  const cargaUtil = queCargan.length && queCargan.every((v) => v.cargaUtilKg)
    ? { kilos: queCargan.reduce((s, v) => s + (v.cargaUtilKg ?? 0), 0), de: queCargan.map((v) => v.matricula).join(" con ") }
    : null;
  const llevaAdr = resumenAdr(form.lineas) !== null;
  const sinEquipo = [vehiculo, remolque].find((v) => v && !v.equipoAdr)?.matricula ?? null;

  async function guardar() {
    let cuerpo: ReturnType<typeof cuerpoCarta>;
    try {
      cuerpo = cuerpoCarta({ ...form, vehiculoId: vehiculo && !manual.vehiculo ? vehiculo.id : "", remolqueId: remolque && !manual.remolque ? remolque.id : "", conductorId: conductor && !manual.conductor ? conductor.id : "" });
    } catch (e) {
      if (e instanceof ErrorCarta) throw new ErrorFicha(e.message, e.pestana);
      throw e;
    }
    let guardada: CartaPorte | undefined;
    try {
      guardada = carta ? await api.put<CartaPorte>(`/cartas-porte/${carta.id}`, cuerpo) : await api.post<CartaPorte>("/cartas-porte", cuerpo);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      if (!carta || !(e instanceof ApiError) || e.codigo !== "cartaporte.deca_motivo") throw new ErrorFicha(mensaje, pestanaCarta(mensaje));
      guardada = await conMotivo(mensaje, (motivoCambio) => api.put<CartaPorte>(`/cartas-porte/${carta.id}`, { ...cuerpo, motivoCambio }));
    }
    const numero = guardada?.numeroCompleto ?? carta?.numeroCompleto ?? "";
    const faltan = guardada?.datosPendientes ?? [];
    const base = carta ? `Carta de porte ${numero} guardada.` : `Carta de porte ${numero} creada.`;
    const queda = faltan.length
      ? ` Le falta: ${faltan.join(", ")}.`
      : guardada?.estadoDeca === "Pendiente"
        ? " Falta emitir su DeCA."
        : (guardada?.deca?.version ?? 0) > (carta?.deca?.version ?? 0)
          ? " Su DeCA ha cambiado: haz llegar la copia nueva al conductor."
          : "";
    onGuardado(base + queda);
  }

  // Espera a que se escriba el motivo y se guarde con él; si no se quiere dar, la ficha sigue abierta con lo cambiado.
  function conMotivo(mensaje: string, enviar: (motivo: string) => Promise<CartaPorte | undefined>) {
    setMotivo("");
    return new Promise<CartaPorte | undefined>((resolver, rechazar) => {
      setCambio({
        mensaje,
        enviar: async (m) => {
          const r = await enviar(m);
          setCambio(null);
          resolver(r);
        },
        cancelar: () => {
          setCambio(null);
          rechazar(new ErrorFicha("No se ha guardado: falta el motivo del cambio."));
        },
      });
    });
  }

  /** La carta guardada ha cambiado sin cerrar la ficha (DeCA emitido, carta anulada). */
  function refrescar(c: CartaPorte) {
    setCarta(c);
    setForm(formularioDe(c));
    onCambio();
  }

  async function imprimir() {
    if (!carta) return;
    setImprimiendo(true);
    setAvisoImprimir(null);
    try {
      await descargarCarta(carta);
    } catch (e) {
      setAvisoImprimir(e instanceof Error ? e.message : "No se pudo generar el PDF.");
    } finally {
      setImprimiendo(false);
    }
  }

  async function anular() {
    if (!carta) return;
    const r = await api.post<CartaPorte>(`/cartas-porte/${carta.id}/anular`, { motivo });
    if (r) refrescar(r);
    setAnulando(false);
  }

  if (cargando) return <p className="muted">Cargando…</p>;
  if (errorCarga) {
    return (
      <div className="aviso error" role="alert">
        {errorCarga}
        <button type="button" className="btn small secondary" onClick={onCerrar}>Volver a la lista</button>
      </div>
    );
  }

  const titulo = carta ? `Carta de porte ${carta.numeroCompleto}` : albaran ? `Nueva carta de porte del albarán ${albaran.numero}` : "Nueva carta de porte";
  const pendientes = carta?.datosPendientes ?? [];
  const subtitulo = carta ? (
    <>
      <span>{carta.destinatarioNombre}</span>
      <span>· Expedida el {fecha(carta.fechaExpedicion)}</span>
      {carta.albaranNumero && <span>· Albarán {carta.albaranId ? <Enlace a={`/albaranes/${carta.albaranId}`}>{carta.albaranNumero}</Enlace> : carta.albaranNumero}</span>}
      {anulada ? (
        <span className="pill err">Anulada</span>
      ) : carta.estadoDeca === "Emitido" ? (
        <span className="pill ok">DeCA emitido</span>
      ) : pendientes.length ? (
        <span className="pill warn">Faltan {pendientes.length} {pendientes.length === 1 ? "dato" : "datos"} del documento de control</span>
      ) : carta.estadoDeca === "Pendiente" ? (
        <span className="pill warn">Falta emitir el DeCA</span>
      ) : carta.exencionDeca !== "Ninguna" || carta.modalidad === "MediosPropios" ? (
        <span className="pill">No necesita DeCA</span>
      ) : (
        <span className="pill ok">Documento de control completo</span>
      )}
    </>
  ) : undefined;

  const cargador = carta
    ? { nombre: carta.remitenteNombre, nif: carta.remitenteNif ?? "", domicilio: carta.remitenteDomicilio ?? "" }
    : { nombre: empresa?.razonSocial ?? "", nif: empresa?.nif ?? "", domicilio: empresa ? domicilio(empresa) : "" };
  // Clase, marca y modelo: de la flota del transportista o, si la matrícula no está en ella, lo que guardó la carta.
  const guardada = (escrita: string, enCarta: string | null | undefined, descripcion: string | null | undefined) =>
    enCarta && descripcion && normalizarMatricula(escrita) === enCarta ? `${enCarta}: ${descripcion}` : null;
  const descVehiculo = vehiculo ? `${vehiculo.matricula}: ${describir(vehiculo)}` : guardada(form.matricula, carta?.matricula, carta?.vehiculoDescripcion);
  const descRemolque = remolque
    ? `${remolque.matricula}: ${describir(remolque)}`
    : guardada(form.matriculaRemolque, carta?.matriculaRemolque, carta?.remolqueDescripcion);
  const sinRemolque = (vehiculo?.tipo === "Tractora" || (!vehiculo && carta?.requiereRemolque && normalizarMatricula(form.matricula) === carta.matricula)) && !form.matriculaRemolque.trim();

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      contenido: (
        <fieldset className="ficha-campos" disabled={anulada}>
          {anulada && (
            <div className="aviso error" role="status">
              Anulada{carta?.anuladaEn ? ` el ${fecha(carta.anuladaEn)}` : ""}: {(carta?.motivoAnulacion ?? "").replace(/[\s.]+$/, "")}. Conserva su número, pero ya no vale para ningún transporte.
            </div>
          )}
          {albaran && albaran.yaEmitidas.length > 0 && (
            <div className="aviso" role="status">
              El albarán {albaran.numero} ya tiene {albaran.yaEmitidas.length === 1 ? "la carta de porte" : "las cartas de porte"}{" "}
              {albaran.yaEmitidas.map((c, i) => (
                <span key={c.id}>{i ? ", " : ""}{ir ? <button type="button" className="enlace" onClick={() => ir(`/cartas-porte/${c.id}`)}>{c.numeroCompleto}</button> : c.numeroCompleto}</span>
              ))}. Al guardar esta tendrá otra más.
            </div>
          )}
          {!anulada && pendientes.length > 0 && (
            <div className="aviso" role="status">Para circular, al documento de control le falta: {pendientes.join(", ")}.</div>
          )}
          <div className="rejilla">
            <Campo etiqueta="Fecha de expedición" id="cp_fecha">
              <input id="cp_fecha" type="date" value={form.fechaExpedicion} onChange={(e) => set("fechaExpedicion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Fecha de carga" id="cp_carga">
              <input id="cp_carga" type="date" value={form.fechaCarga} onChange={(e) => set("fechaCarga", e.target.value)} />
            </Campo>
            <Campo etiqueta="Fecha de entrega" id="cp_entrega">
              <input id="cp_entrega" type="date" value={form.fechaEntrega} min={form.fechaCarga || undefined} onChange={(e) => set("fechaEntrega", e.target.value)} />
            </Campo>

            <h3 className="seccion-ficha">Destinatario</h3>
            <Campo etiqueta="Cliente" id="cp_cliente" ancho={4}>
              <SelectorMaestro id="cp_cliente" valor={form.destinatarioClienteId} opciones={clientes} onCambio={(v) => void elegirCliente(v)} vacioTexto="Otro destinatario: escribir sus datos" />
            </Campo>
            <Campo etiqueta="Portes" id="cp_portes">
              <select id="cp_portes" value={form.portes} onChange={(e) => set("portes", e.target.value as CondicionPortes)}>
                {PORTES.map((p) => (
                  <option key={p.valor} value={p.valor}>{p.nombre}</option>
                ))}
              </select>
            </Campo>
            {!form.destinatarioClienteId && (
              <Campo etiqueta="Nombre o razón social" id="cp_dest_nombre" ancho={4}>
                <input id="cp_dest_nombre" maxLength={200} value={form.destinatarioNombre} onChange={(e) => set("destinatarioNombre", e.target.value)} />
              </Campo>
            )}
            <Campo etiqueta="NIF" id="cp_dest_nif">
              <input id="cp_dest_nif" className="mono" maxLength={25} value={form.destinatarioNif} readOnly={!!form.destinatarioClienteId}
                onChange={(e) => set("destinatarioNif", e.target.value)} />
            </Campo>
            <Campo etiqueta="Domicilio" id="cp_dest_dom" ancho={form.destinatarioClienteId ? 4 : 6}>
              <input id="cp_dest_dom" maxLength={200} value={form.destinatarioDomicilio} readOnly={!!form.destinatarioClienteId}
                onChange={(e) => set("destinatarioDomicilio", e.target.value)} />
            </Campo>

            <h3 className="seccion-ficha">Ruta</h3>
            <Campo etiqueta="Lugar de origen (carga)" id="cp_origen" ancho={3}>
              <input id="cp_origen" maxLength={200} value={form.lugarOrigen} onChange={(e) => set("lugarOrigen", e.target.value)} />
            </Campo>
            <Campo etiqueta="Lugar de destino (entrega)" id="cp_destino" ancho={3}>
              <input id="cp_destino" maxLength={200} value={form.lugarDestino} onChange={(e) => set("lugarDestino", e.target.value)} />
            </Campo>

            <h3 className="seccion-ficha">Cargador contractual</h3>
            <Campo etiqueta="Razón social" id="cp_rem_nombre" ancho={3}>
              <input id="cp_rem_nombre" value={cargador.nombre} readOnly />
            </Campo>
            <Campo etiqueta="NIF" id="cp_rem_nif" ancho={1}>
              <input id="cp_rem_nif" className="mono" value={cargador.nif} readOnly />
            </Campo>
            <Campo etiqueta="Domicilio" id="cp_rem_dom">
              <input id="cp_rem_dom" value={cargador.domicilio} readOnly />
            </Campo>
          </div>
        </fieldset>
      ),
    },
    {
      id: "transporte",
      titulo: "Transporte",
      contenido: (
        <fieldset className="ficha-campos" disabled={anulada}>
          <div className="rejilla">
            <Campo etiqueta="Transportista" id="cp_transp" ancho={4}>
              <SelectorMaestro id="cp_transp" valor={form.transportistaId} opciones={transportistas} onCambio={elegirTransportista} vacioTexto="Otro transportista: escribir sus datos" />
            </Campo>
            <Campo etiqueta="Modalidad" id="cp_modalidad">
              {form.transportistaId ? (
                <input id="cp_modalidad" value={nombreModalidad(form.modalidad)} readOnly />
              ) : (
                <select id="cp_modalidad" value={form.modalidad} onChange={(e) => set("modalidad", e.target.value as ModalidadTransporte)}>
                  {MODALIDADES.map((m) => (
                    <option key={m.valor} value={m.valor}>{m.nombre}</option>
                  ))}
                </select>
              )}
            </Campo>
            {!form.transportistaId && (
              <Campo etiqueta="Nombre o razón social" id="cp_tr_nombre" ancho={4}>
                <input id="cp_tr_nombre" maxLength={200} value={form.transportistaNombre} onChange={(e) => set("transportistaNombre", e.target.value)} />
              </Campo>
            )}
            <Campo etiqueta="NIF" id="cp_tr_nif">
              <input id="cp_tr_nif" className="mono" maxLength={25} value={form.transportistaNif} readOnly={!!form.transportistaId} onChange={(e) => set("transportistaNif", e.target.value)} />
            </Campo>
            <Campo etiqueta="Domicilio" id="cp_tr_dom" ancho={4}>
              <input id="cp_tr_dom" maxLength={200} value={form.transportistaDomicilio} readOnly={!!form.transportistaId} onChange={(e) => set("transportistaDomicilio", e.target.value)} />
            </Campo>
            <Campo etiqueta="Autorización de transporte" id="cp_tr_aut">
              <input id="cp_tr_aut" className="mono" maxLength={30} value={form.transportistaAutorizacion} readOnly={!!form.transportistaId}
                onChange={(e) => set("transportistaAutorizacion", e.target.value)} />
            </Campo>
            {form.modalidad === "Carretera" && (
              <Campo etiqueta="Documento de control electrónico (DeCA)" id="cp_exencion" ancho={4}>
                <select id="cp_exencion" value={form.exencionDeca} onChange={(e) => set("exencionDeca", e.target.value as ExencionDeca)}>
                  {EXENCIONES.map((x) => (
                    <option key={x.valor} value={x.valor}>{x.nombre}</option>
                  ))}
                </select>
              </Campo>
            )}

            <h3 className="seccion-ficha">Vehículo y conductor</h3>
            <Campo etiqueta="Vehículo" id="cp_vehiculo">
              {transportista ? (
                <select id="cp_vehiculo" value={valorSelector(vehiculo, form.matricula, manual.vehiculo)} onChange={(e) => elegirDeFlota("vehiculo", e.target.value)}>
                  <option value="">Sin indicar</option>
                  {motrices.map((v) => (
                    <option key={v.id} value={v.id}>{v.matricula} · {nombreTipoVehiculo(v.tipo)}{v.activo ? "" : " (fuera de uso)"}</option>
                  ))}
                  <option value={OTRO}>Otro: escribir la matrícula</option>
                </select>
              ) : (
                <input id="cp_vehiculo" className="mono" maxLength={20} value={form.matricula} aria-label="Matrícula del vehículo"
                  onChange={(e) => set("matricula", e.target.value)} onBlur={(e) => set("matricula", normalizarMatricula(e.target.value))} />
              )}
            </Campo>
            {transportista && valorSelector(vehiculo, form.matricula, manual.vehiculo) === OTRO && (
              <Campo etiqueta="Matrícula del vehículo" id="cp_matricula" ancho={1}>
                <input id="cp_matricula" className="mono" maxLength={20} value={form.matricula}
                  onChange={(e) => set("matricula", e.target.value)} onBlur={(e) => set("matricula", normalizarMatricula(e.target.value))} />
              </Campo>
            )}
            <Campo etiqueta="Semirremolque o remolque" id="cp_remolque">
              {transportista ? (
                <select id="cp_remolque" value={valorSelector(remolque, form.matriculaRemolque, manual.remolque)} onChange={(e) => elegirDeFlota("remolque", e.target.value)}>
                  <option value="">Sin remolque</option>
                  {remolques.map((v) => (
                    <option key={v.id} value={v.id}>{v.matricula} · {nombreTipoVehiculo(v.tipo)}{v.refrigerado ? " frigorífico" : ""}{v.activo ? "" : " (fuera de uso)"}</option>
                  ))}
                  <option value={OTRO}>Otro: escribir la matrícula</option>
                </select>
              ) : (
                <input id="cp_remolque" className="mono" maxLength={20} value={form.matriculaRemolque} aria-label="Matrícula del semirremolque"
                  onChange={(e) => set("matriculaRemolque", e.target.value)} onBlur={(e) => set("matriculaRemolque", normalizarMatricula(e.target.value))} />
              )}
            </Campo>
            {transportista && valorSelector(remolque, form.matriculaRemolque, manual.remolque) === OTRO && (
              <Campo etiqueta="Matrícula del remolque" id="cp_matricula_rem" ancho={1}>
                <input id="cp_matricula_rem" className="mono" maxLength={20} value={form.matriculaRemolque}
                  onChange={(e) => set("matriculaRemolque", e.target.value)} onBlur={(e) => set("matriculaRemolque", normalizarMatricula(e.target.value))} />
              </Campo>
            )}
            {(descVehiculo || descRemolque) && (
              <Campo etiqueta="Vehículos" id="cp_desc" ancho={6}>
                <input id="cp_desc" readOnly value={[descVehiculo, descRemolque].filter(Boolean).join("   ·   ")} />
              </Campo>
            )}
            {sinRemolque && (
              <div className="aviso nota-fila" role="status">Con cabeza tractora, el documento de control lleva también la matrícula del semirremolque.</div>
            )}
            <Campo etiqueta="Conductor" id="cp_conductor" ancho={transportista ? 2 : 3}>
              {transportista ? (
                <select id="cp_conductor" value={valorSelector(conductor, form.conductorNombre, manual.conductor)} onChange={(e) => elegirConductor(e.target.value)}>
                  <option value="">Sin indicar</option>
                  {conductores.map((c) => (
                    <option key={c.id} value={c.id}>{c.nombre}{c.documento ? ` · ${c.documento}` : ""}{c.activo ? "" : " (ya no conduce)"}</option>
                  ))}
                  <option value={OTRO}>Otro: escribir sus datos</option>
                </select>
              ) : (
                <input id="cp_conductor" maxLength={120} value={form.conductorNombre} aria-label="Nombre del conductor" onChange={(e) => set("conductorNombre", e.target.value)} />
              )}
            </Campo>
            {transportista && valorSelector(conductor, form.conductorNombre, manual.conductor) === OTRO && (
              <Campo etiqueta="Nombre del conductor" id="cp_cond_nombre">
                <input id="cp_cond_nombre" maxLength={120} value={form.conductorNombre} onChange={(e) => set("conductorNombre", e.target.value)} />
              </Campo>
            )}
            <Campo etiqueta="DNI o NIE del conductor" id="cp_cond_doc">
              <input id="cp_cond_doc" className="mono" maxLength={20} value={form.conductorDocumento} readOnly={!!conductor && !manual.conductor}
                onChange={(e) => set("conductorDocumento", e.target.value)} />
            </Campo>
            {(llevaAdr || form.conductorAdrHasta) && (
              <Campo etiqueta="Certificado ADR hasta" id="cp_cond_adr">
                <input id="cp_cond_adr" type="date" value={form.conductorAdrHasta} readOnly={!!conductor && !manual.conductor} onChange={(e) => set("conductorAdrHasta", e.target.value)} />
              </Campo>
            )}
            <Campo etiqueta="Temperatura de transporte" id="cp_temp">
              <input id="cp_temp" maxLength={40} value={form.temperatura} onChange={(e) => set("temperatura", e.target.value)} />
            </Campo>
            <Campo etiqueta="Autorización especial de circulación" id="cp_aut_esp">
              <input id="cp_aut_esp" className="mono" maxLength={60} value={form.autorizacionEspecial} onChange={(e) => set("autorizacionEspecial", e.target.value)} />
            </Campo>
          </div>
        </fieldset>
      ),
    },
    {
      id: "mercancias",
      titulo: `Mercancías${form.lineas.filter((l) => l.descripcion.trim()).length ? ` (${form.lineas.filter((l) => l.descripcion.trim()).length})` : ""}`,
      contenido: (
        <MercanciasCarta
          lineas={form.lineas}
          onCambiar={(cambio) => setForm((f) => ({ ...f, lineas: cambio(f.lineas) }))}
          cargaUtil={cargaUtil}
          // El conductor y el vehículo de una agencia los pone ella.
          avisosAdr={(r) => (r.pideAdr && form.modalidad !== "Agencia"
            ? avisosTransporteAdr({ conductor: form.conductorNombre.trim(), adrHasta: form.conductorAdrHasta, fechaCarga: form.fechaCarga, vehiculoSinEquipo: sinEquipo })
            : [])}
          soloLectura={anulada}
        />
      ),
    },
    ...(carta && (carta.modalidad === "Carretera" || carta.deca)
      ? [{
          id: "deca",
          titulo: "DeCA",
          contenido: (
            <DecaCarta
              carta={carta}
              sinGuardar={haCambiado(form, carta)}
              email={transportista?.email ?? ""}
              telefono={(transportista?.conductores ?? []).find((c) => c.nombre === carta.conductorNombre)?.telefono ?? ""}
              onCambio={refrescar}
            />
          ),
        }]
      : []),
    ...(carta ? [{ id: "documentos", titulo: "Documentos relacionados", contenido: <TrazaDocumento tipo="CartaPorte" id={carta.id} version={carta.estado} /> }] : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <fieldset className="ficha-campos" disabled={anulada}>
          <div className="rejilla">
            <Campo etiqueta="Observaciones (se imprimen en la carta)" id="cp_obs" ancho={6}>
              <textarea id="cp_obs" rows={5} maxLength={1000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
            </Campo>
            {carta && (
              <>
                <h3 className="seccion-ficha">Registro</h3>
                <Campo etiqueta="Creada" id="cp_creada">
                  <input id="cp_creada" value={fecha(carta.creadoEn)} readOnly />
                </Campo>
                <Campo etiqueta="Última modificación" id="cp_modif">
                  <input id="cp_modif" value={fecha(carta.actualizadoEn)} readOnly />
                </Campo>
              </>
            )}
          </div>
        </fieldset>
      ),
    },
  ];

  const acciones = carta ? (
    <>
      <button type="button" className="btn small secondary" onClick={() => void imprimir()} disabled={imprimiendo}>{imprimiendo ? "Generando…" : "Imprimir"}</button>
      {!anulada && (
        <button type="button" className="btn small ghost" onClick={() => { setMotivo(""); setAnulando(true); }}>Anular</button>
      )}
      {avisoImprimir && <span className="ficha-error" role="alert">{avisoImprimir}</span>}
    </>
  ) : undefined;

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={acciones} soloLectura={anulada}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {anulando && carta && (
        <Confirmacion titulo={`Anular la carta de porte ${carta.numeroCompleto}`} textoAceptar="Anular" peligro onAceptar={anular} onCancelar={() => setAnulando(false)}>
          Conserva su número y sus datos, pero ya no vale para ningún transporte ni se puede corregir.
          <label htmlFor="cp_motivo" className="etiqueta-bloque">Motivo</label>
          <textarea id="cp_motivo" rows={3} maxLength={300} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
        </Confirmacion>
      )}
      {cambio && (
        <Confirmacion titulo="Motivo del cambio" textoAceptar="Guardar" onAceptar={() => cambio.enviar(motivo)} onCancelar={cambio.cancelar}>
          {cambio.mensaje} El documento conserva lo que decía, marcado como que ya no vale, con este motivo.
          <label htmlFor="cp_motivo_cambio" className="etiqueta-bloque">Motivo</label>
          <textarea id="cp_motivo_cambio" rows={3} maxLength={300} value={motivo} onChange={(e) => setMotivo(e.target.value)} />
        </Confirmacion>
      )}
    </>
  );
}
