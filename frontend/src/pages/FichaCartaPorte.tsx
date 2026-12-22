import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { Confirmacion } from "../components/BajaTercero";
import { fecha } from "../lib/format";
import {
  cuerpoCarta, descargarCarta, domicilio, ErrorCarta, formularioDe, formularioVacio, leerNumero, mercanciaVacia, MODALIDADES,
  nombreModalidad, pestanaCarta, PORTES,
  type CartaPorte, type FilaMercancia, type FormularioCarta, type ModalidadTransporte,
} from "../lib/cartasPorte";
import { nombreTipoVehiculo, normalizarMatricula, type Transportista, type VehiculoTransportista } from "../lib/transportistas";
import type { Cliente, CondicionPortes } from "../lib/tipos";

interface Props {
  /** La carta a abrir; null para hacer una nueva. */
  cartaId: string | null;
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

/** Clase, marca y modelo y si es frigorífico, como en la carta: «Cabeza tractora · Volvo FH 500 · frigorífico». */
const describir = (v: VehiculoTransportista) =>
  [nombreTipoVehiculo(v.tipo), v.marcaModelo, v.refrigerado && !/frigor/i.test(v.marcaModelo ?? "") ? "frigorífico" : null].filter(Boolean).join(" · ");

/**
 * Ficha de una carta de porte (documento de control del transporte por carretera): fechas, destinatario y ruta;
 * transportista, vehículo, semirremolque y conductor, elegidos de la ficha del transportista o escritos; mercancías con
 * lote y embalaje; notas. Avisa de los datos que le faltan al documento de control, se imprime y se anula con motivo.
 */
export function FichaCartaPorte({ cartaId, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [carta, setCarta] = useState<CartaPorte | null>(null);
  const [cargando, setCargando] = useState(!!cartaId);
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
    lista<Transportista>("/transportistas").then(setTransportistas);
    api.get<EmpresaActual>("/empresas/actual").then((e) => setEmpresa(e ?? null)).catch(() => setEmpresa(null));
  }, []);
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
      portes: (cliente.portes as CondicionPortes | undefined) ?? f.portes,
    }));
    // En una carta nueva se propone su transportista habitual.
    const habitual = transportistas.find((t) => t.id === cliente.transportistaHabitualId && t.activo);
    if (!carta && habitual && !form.transportistaId) elegirTransportista(habitual.id);
    // El destino es su dirección de envío, si tiene.
    if (cliente.sujetoId) {
      const direcciones = await api.get<DireccionEnvio[]>(`/sujetos/${cliente.sujetoId}/direcciones`).catch(() => [] as DireccionEnvio[]);
      const envio = (direcciones ?? []).filter((d) => d.uso === "Envio").sort((a, b) => Number(b.predeterminada) - Number(a.predeterminada))[0];
      if (envio) setForm((f) => (f.destinatarioClienteId === cliente.id ? { ...f, lugarDestino: domicilio(envio) || f.lugarDestino } : f));
    }
  }

  function elegirTransportista(id: string) {
    const t = transportistas.find((x) => x.id === id);
    setManual({ vehiculo: false, remolque: false, conductor: false });
    if (!t) {
      setForm((f) => ({
        ...f, transportistaId: "", transportistaNombre: "", transportistaNif: "", transportistaDomicilio: "", transportistaAutorizacion: "",
        vehiculoId: "", matricula: "", remolqueId: "", matriculaRemolque: "", conductorId: "", conductorNombre: "", conductorDocumento: "",
      }));
      return;
    }
    // Si solo tiene un vehículo, un remolque (con tractora) o un conductor en uso, ya quedan puestos.
    const solo = <T,>(l: T[]) => (l.length === 1 ? l[0] : undefined);
    const v = solo(t.vehiculos.filter((x) => x.activo && !esRemolque(x)));
    const r = v?.tipo === "Tractora" ? solo(t.vehiculos.filter((x) => x.activo && esRemolque(x))) : undefined;
    const c = solo(t.conductores.filter((x) => x.activo));
    setForm((f) => ({
      ...f,
      transportistaId: t.id, modalidad: MODALIDAD_DE_TIPO[t.tipo], transportistaNombre: t.nombre, transportistaNif: t.nifFiscal ?? "",
      transportistaDomicilio: domicilio(t), transportistaAutorizacion: t.autorizacion ?? "",
      vehiculoId: v?.id ?? "", matricula: v?.matricula ?? "", remolqueId: r?.id ?? "", matriculaRemolque: r?.matricula ?? "",
      conductorId: c?.id ?? "", conductorNombre: c?.nombre ?? "", conductorDocumento: c?.documento ?? "",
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
    }));
  }

  const setLinea = (clave: string, cambio: Partial<FilaMercancia>) => setForm((f) => ({ ...f, lineas: f.lineas.map((l) => (l.clave === clave ? { ...l, ...cambio } : l)) }));
  const totalBultos = form.lineas.reduce((s, l) => s + (leerNumero(l.bultos) || 0), 0);
  const totalPeso = form.lineas.reduce((s, l) => s + (leerNumero(l.pesoKg) || 0), 0);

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
      throw new ErrorFicha(mensaje, pestanaCarta(mensaje));
    }
    const numero = guardada?.numeroCompleto ?? carta?.numeroCompleto ?? "";
    const faltan = guardada?.datosPendientes ?? [];
    const base = carta ? `Carta de porte ${numero} guardada.` : `Carta de porte ${numero} creada.`;
    onGuardado(faltan.length ? `${base} Le falta: ${faltan.join(", ")}.` : base);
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
    if (r) {
      setCarta(r);
      setForm(formularioDe(r));
    }
    setAnulando(false);
    onCambio();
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

  const titulo = carta ? `Carta de porte ${carta.numeroCompleto}` : "Nueva carta de porte";
  const pendientes = carta?.datosPendientes ?? [];
  const subtitulo = carta ? (
    <>
      <span>{carta.destinatarioNombre}</span>
      <span>· Expedida el {fecha(carta.fechaExpedicion)}</span>
      {anulada ? (
        <span className="pill err">Anulada</span>
      ) : pendientes.length ? (
        <span className="pill warn">Faltan {pendientes.length} {pendientes.length === 1 ? "dato" : "datos"} del documento de control</span>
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
            <Campo etiqueta="DNI o NIE del conductor" id="cp_cond_doc" ancho={1}>
              <input id="cp_cond_doc" className="mono" maxLength={20} value={form.conductorDocumento} readOnly={!!conductor && !manual.conductor}
                onChange={(e) => set("conductorDocumento", e.target.value)} />
            </Campo>
            <Campo etiqueta="Temperatura de transporte" id="cp_temp">
              <input id="cp_temp" maxLength={40} value={form.temperatura} onChange={(e) => set("temperatura", e.target.value)} />
            </Campo>
          </div>
        </fieldset>
      ),
    },
    {
      id: "mercancias",
      titulo: `Mercancías${form.lineas.filter((l) => l.descripcion.trim()).length ? ` (${form.lineas.filter((l) => l.descripcion.trim()).length})` : ""}`,
      contenido: (
        <fieldset className="ficha-campos" disabled={anulada}>
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-flota tabla-mercancias" aria-label="Mercancías">
              <thead>
                <tr>
                  <th>Mercancía</th>
                  <th>Lote</th>
                  <th>Embalaje</th>
                  <th className="num">Bultos</th>
                  <th className="num">Peso (kg)</th>
                  <th />
                </tr>
              </thead>
              <tbody>
                {form.lineas.map((l, i) => (
                  <tr key={l.clave}>
                    <td className="col-texto">
                      <input aria-label={`Mercancía ${i + 1}`} maxLength={300} value={l.descripcion} onChange={(e) => setLinea(l.clave, { descripcion: e.target.value })} />
                    </td>
                    <td className="col-corto">
                      <input aria-label={`Lote de la mercancía ${i + 1}`} className="mono" maxLength={80} value={l.lote} onChange={(e) => setLinea(l.clave, { lote: e.target.value })} />
                    </td>
                    <td className="col-corto">
                      <input aria-label={`Embalaje de la mercancía ${i + 1}`} maxLength={40} value={l.embalaje} onChange={(e) => setLinea(l.clave, { embalaje: e.target.value })} />
                    </td>
                    <td>
                      <input aria-label={`Bultos de la mercancía ${i + 1}`} inputMode="numeric" className="num" value={l.bultos} onChange={(e) => setLinea(l.clave, { bultos: e.target.value })} />
                    </td>
                    <td>
                      <input aria-label={`Peso de la mercancía ${i + 1}`} inputMode="decimal" className="num" value={l.pesoKg} onChange={(e) => setLinea(l.clave, { pesoKg: e.target.value })} />
                    </td>
                    <td className="acciones-fila">
                      <button type="button" className="btn small ghost" aria-label={`Quitar la mercancía ${i + 1}`} disabled={form.lineas.length === 1}
                        onClick={() => setForm((f) => ({ ...f, lineas: f.lineas.filter((x) => x.clave !== l.clave) }))}>Quitar</button>
                    </td>
                  </tr>
                ))}
              </tbody>
              <tfoot>
                <tr>
                  <td colSpan={3}><strong>Total</strong></td>
                  <td className="num"><strong>{totalBultos.toLocaleString("es-ES")}</strong></td>
                  <td className="num"><strong>{totalPeso.toLocaleString("es-ES", { maximumFractionDigits: 3 })}</strong></td>
                  <td />
                </tr>
              </tfoot>
            </table>
          </div>
          {!anulada && (
            <div className="pie-lista">
              <button type="button" className="btn small secondary" onClick={() => setForm((f) => ({ ...f, lineas: [...f.lineas, mercanciaVacia()] }))}>+ Añadir mercancía</button>
            </div>
          )}
        </fieldset>
      ),
    },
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
    </>
  );
}
