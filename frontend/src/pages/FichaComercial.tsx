import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { AvisoIdentidad, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { SeccionRegistro, useBajaTercero, Confirmacion } from "../components/BajaTercero";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { proponerAcreedor } from "../lib/acreedores";
import { fecha } from "../lib/format";
import { DEVENGOS, type Devengo, type Periodo } from "../lib/comisiones";
import { PestanaLiquidaciones } from "../components/LiquidacionesComisiones";
import {
  ambitoRegla, cuerpoComercial, ErrorComercial, formularioDe, formularioVacio, nuevaClave, TIPOS_COMERCIAL,
  type ClienteDeComercial, type Comercial, type FilaComision, type FormularioComercial, type TipoComercial,
} from "../lib/comerciales";
import type { DescripcionTipoAcreedor, Opcion } from "../lib/tipos";

interface Familia { id: string; nombre: string; rutaCompleta: string; activo: boolean; }
interface ClienteLista { id: string; codigo: string | null; nombre: string; nombreComercial?: string | null; activo?: boolean; }

/** Opciones de un desplegable más las citadas por reglas guardadas que ya no están en la lista (marcadas de baja). */
function conGuardadas(opciones: Opcion[], citadas: [string | null, string | null][]): Opcion[] {
  const extra: Opcion[] = [];
  for (const [id, nombre] of citadas) {
    if (id && !opciones.some((o) => o.id === id) && !extra.some((o) => o.id === id)) extra.push({ id, nombre: nombre ?? "(sin nombre)", activo: false });
  }
  return extra.length ? [...opciones, ...extra] : opciones;
}

/** Pestaña en la que se corrige un error del servidor. */
export function pestanaComercial(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (m.startsWith("comisión particular") || m.includes("comisiones particulares")) return "comisiones";
  if (m.startsWith("persona de contacto")) return "personas";
  if (m.includes("email") || m.includes("teléfono") || m.includes("móvil") || m.includes("web")) return "contacto";
  if (m.includes("observaciones")) return "notas";
  return "datos";
}

interface Props {
  /** El comercial a editar; null para darlo de alta. */
  comercial: Comercial | null;
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra; el comercial como quedó y el mensaje para el usuario. */
  onGuardado: (comercial: Comercial | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta: hay que refrescar la lista. */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
  /** Periodo con el que se abre la pestaña Liquidaciones (por defecto, el mes anterior). */
  periodoLiquidacion?: Periodo;
}

/**
 * Ficha de un comercial (vendedor de la casa o agente externo): datos e identidad (sujeto), contacto, personas,
 * comisiones particulares por cliente y familia, clientes que atiende (con traspaso) y notas.
 */
export function FichaComercial({ comercial, onCerrar, onGuardado, onCambio, pestana, periodoLiquidacion }: Props) {
  const [editando, setEditando] = useState<Comercial | null>(comercial);
  const [form, setForm] = useState<FormularioComercial>(() => (comercial ? formularioDe(comercial) : formularioVacio()));
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [acreedores, setAcreedores] = useState<Opcion[]>([]);
  const [clientes, setClientes] = useState<Opcion[]>([]);
  const [familias, setFamilias] = useState<Opcion[]>([]);
  const [tipoComisionista, setTipoComisionista] = useState<DescripcionTipoAcreedor | null>(null);
  const [avisoAcreedor, setAvisoAcreedor] = useState<{ texto: string; error: boolean } | null>(null);
  const [creandoAcreedor, setCreandoAcreedor] = useState(false);

  useEffect(() => {
    if (comercial) return;
    api.get<{ codigo: string }>("/comerciales/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
  }, [comercial]);
  useEffect(() => {
    const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => r ?? []).catch(() => [] as T[]);
    lista<Comercial>("/comerciales").then((l) =>
      setComerciales(l.filter((c) => c.id !== comercial?.id).map((c) => ({ id: c.id, nombre: c.nombre, codigo: c.codigo, activo: c.activo }))),
    );
    lista<Opcion>("/proveedores?clase=acreedor&incluirInactivos=true").then(setAcreedores);
    lista<ClienteLista>("/clientes").then((l) => setClientes(l.map((c) => ({ id: c.id, nombre: c.nombreComercial || c.nombre, codigo: c.codigo, activo: c.activo }))));
    lista<Familia>("/familias").then((l) => setFamilias(l.map((f) => ({ id: f.id, nombre: f.rutaCompleta || f.nombre, activo: f.activo }))));
    lista<DescripcionTipoAcreedor>("/proveedores/tipos-acreedor").then((t) => setTipoComisionista(t.find((x) => x.tipo === "Comisionista") ?? null));
  }, [comercial?.id]);

  // Las reglas guardadas pueden citar un cliente o una familia que ya no se listan (de baja): se añaden con su nombre.
  const opcionesClientes = useMemo(() => conGuardadas(clientes, (comercial?.comisiones ?? []).map((r) => [r.clienteId, r.cliente])), [clientes, comercial]);
  const opcionesFamilias = useMemo(() => conGuardadas(familias, (comercial?.comisiones ?? []).map((r) => [r.familiaId, r.familia])), [familias, comercial]);

  const identificacion = useIdentificacion(form.nifFiscal, "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Teléfonos, emails y personas son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujetoContacto = editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujetoContacto, 1);
  const baja = useBajaTercero({
    recurso: "comerciales",
    articulo: "el comercial",
    tercero: editando,
    onEstado: setEditando,
    onEliminado: (mensaje) => onGuardado(undefined, mensaje),
    onCambio,
  });

  const set = <K extends keyof FormularioComercial>(campo: K, valor: FormularioComercial[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));
  function setTipo(tipo: TipoComercial) {
    setForm((f) => ({ ...f, tipo, proveedorId: tipo === "Agente" ? f.proveedorId : "" }));
    setAvisoAcreedor(null);
  }

  // Ficha de acreedor del mismo NIF (mismo sujeto) que aún no se ha enlazado: se propone usarla.
  const acreedorDelNif = identificacion?.valido ? identificacion.roles.find((r) => r.rol === "acreedor") : undefined;

  /** Da de alta su ficha de acreedor (tipo comisionista, con la propuesta fiscal según su NIF) y la enlaza. */
  async function crearAcreedor() {
    if (!form.nombre.trim()) {
      setAvisoAcreedor({ texto: "Escribe antes el nombre del agente.", error: true });
      return;
    }
    setCreandoAcreedor(true);
    try {
      const fiscal = tipoComisionista ? proponerAcreedor(tipoComisionista, form.nifFiscal) : null;
      const creado = await api.post<Opcion>("/proveedores", {
        nombre: form.nombre.trim(),
        nifFiscal: form.nifFiscal.trim() || null,
        pais: form.pais || "ES",
        email: form.email.trim() || null,
        calle: form.calle.trim() || null,
        codigoPostal: form.codigoPostal.trim() || null,
        poblacion: form.poblacion.trim() || null,
        provincia: form.provincia.trim() || null,
        esAcreedor: true,
        tipoAcreedor: "Comisionista",
        ...(fiscal
          ? { regimenIva: fiscal.regimenIva, codigoIvaDefecto: fiscal.codigoIvaDefecto, porcentajeIrpfDefecto: fiscal.porcentajeIrpf, claveRetencion: fiscal.claveRetencion }
          : {}),
      });
      if (creado?.id) {
        setAcreedores((l) => [...l, { id: creado.id, nombre: creado.nombre, codigo: creado.codigo, activo: true }]);
        set("proveedorId", creado.id);
        setAvisoAcreedor({ texto: `Ficha de acreedor ${creado.codigo ?? ""} creada; se enlaza al guardar.`.replace("  ", " "), error: false });
      }
    } catch (e) {
      setAvisoAcreedor({ texto: e instanceof Error ? e.message : "No se pudo crear la ficha de acreedor.", error: true });
    } finally {
      setCreandoAcreedor(false);
    }
  }

  // Comisiones particulares.
  const setRegla = (clave: string, cambio: Partial<FilaComision>) =>
    setForm((f) => ({ ...f, comisiones: f.comisiones.map((r) => (r.clave === clave ? { ...r, ...cambio } : r)) }));
  const anadirRegla = () => setForm((f) => ({ ...f, comisiones: [...f.comisiones, { clave: nuevaClave(), clienteId: "", familiaId: "", porcentaje: f.comisionPorcentaje }] }));
  const quitarRegla = (clave: string) => setForm((f) => ({ ...f, comisiones: f.comisiones.filter((r) => r.clave !== clave) }));

  async function guardar() {
    let datos: ReturnType<typeof cuerpoComercial>;
    try {
      datos = cuerpoComercial(form);
    } catch (e) {
      if (e instanceof ErrorComercial) throw new ErrorFicha(e.message, e.pestana);
      throw e;
    }
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    const fallo = contacto.revisar();
    if (fallo) throw new ErrorFicha(fallo.mensaje, fallo.pestana);

    let guardado: Comercial | undefined;
    try {
      guardado = editando ? await api.put<Comercial>(`/comerciales/${editando.id}`, datos) : await api.post<Comercial>("/comerciales", datos);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaComercial(mensaje));
    }
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto);
    } catch (e) {
      // La ficha ya está guardada: queda abierta (ya como existente) para corregir el contacto y volver a guardar.
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      if (!editando && guardado?.id) setEditando(guardado);
      onCambio();
      throw new ErrorFicha(editando ? mensaje : `Comercial dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaComercial(mensaje));
    }
    onGuardado(guardado ?? editando ?? undefined, editando ? "Comercial guardado." : "Comercial dado de alta.");
  }

  const titulo = editando ? editando.nombre : "Nuevo comercial";
  const tipoTexto = TIPOS_COMERCIAL.find((t) => t.valor === (editando?.tipo ?? form.tipo))?.nombre;
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">Comercial {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {tipoTexto && <span>· {tipoTexto}</span>}
      {editando.activo === false && <span className="pill err">{editando.fechaBaja ? `De baja desde ${fecha(editando.fechaBaja)}` : "De baja"}</span>}
    </>
  ) : siguienteCodigo ? (
    <span className="mono">Código {form.codigo.trim() || siguienteCodigo}</span>
  ) : undefined;

  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      conError: !!errorNif,
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Código" id="co_codigo" ancho={1}>
              <input id="co_codigo" inputMode="numeric" className="mono" value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre y apellidos o razón social" id="co_nombre" ancho={3}>
              <input id="co_nombre" value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="co_nif" error={errorNif}>
              <input id="co_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="Clase" id="co_tipo">
              <select id="co_tipo" value={form.tipo} onChange={(e) => setTipo(e.target.value as TipoComercial)}>
                {TIPOS_COMERCIAL.map((t) => (
                  <option key={t.valor} value={t.valor}>{t.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta="Comisión general (%)" id="co_comision" ancho={1}>
              <input id="co_comision" inputMode="decimal" className="num" value={form.comisionPorcentaje} onChange={(e) => set("comisionPorcentaje", e.target.value)} />
            </Campo>
            <Campo etiqueta="Gana la comisión" id="co_devengo" ancho={1}>
              <select id="co_devengo" value={form.devengo} title={DEVENGOS.find((d) => d.valor === form.devengo)?.ayuda}
                onChange={(e) => set("devengo", e.target.value as Devengo)}>
                {DEVENGOS.map((d) => (
                  <option key={d.valor} value={d.valor}>{d.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta="Depende de (responsable)" id="co_resp">
              <SelectorMaestro id="co_resp" valor={form.responsableId} opciones={comerciales} onCambio={(v) => set("responsableId", v)} vacioTexto="No depende de nadie" />
            </Campo>
            {form.tipo === "Agente" && (
              <>
                <Campo etiqueta="Factura sus comisiones como" id="co_acreedor" ancho={3}>
                  <SelectorMaestro id="co_acreedor" valor={form.proveedorId} opciones={acreedores} onCambio={(v) => { set("proveedorId", v); setAvisoAcreedor(null); }}
                    vacioTexto="Sin ficha de acreedor" />
                </Campo>
                {!form.proveedorId && (
                  <div className="campo ancho-3 campo-casilla">
                    {acreedorDelNif ? (
                      <button type="button" className="btn small secondary" onClick={() => set("proveedorId", acreedorDelNif.id)}>
                        Usar su ficha de acreedor {acreedorDelNif.codigo ?? ""}
                      </button>
                    ) : (
                      sesion.tienePermiso("gasto.gestionar") && (
                        <button type="button" className="btn small secondary" onClick={crearAcreedor} disabled={creandoAcreedor}>
                          {creandoAcreedor ? "Creando…" : "Crear su ficha de acreedor"}
                        </button>
                      )
                    )}
                  </div>
                )}
                {avisoAcreedor && (
                  <div className="campo ancho-6">
                    <div className={avisoAcreedor.error ? "aviso error" : "aviso"} role={avisoAcreedor.error ? "alert" : "status"}>{avisoAcreedor.texto}</div>
                  </div>
                )}
              </>
            )}
            <Campo etiqueta="Domicilio" id="co_calle" ancho={6}>
              <input id="co_calle" value={form.calle} onChange={(e) => set("calle", e.target.value)} />
            </Campo>
            <Campo etiqueta="Código postal" id="co_cp" ancho={1}>
              <input id="co_cp" inputMode="numeric" value={form.codigoPostal} onChange={(e) => setCp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Población" id="co_pob" ancho={2}>
              <input id="co_pob" value={form.poblacion} onChange={(e) => set("poblacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Provincia" id="co_prov">
              <input id="co_prov" value={form.provincia} onChange={(e) => set("provincia", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="co_pais" ancho={1}>
              <SelectorPais id="co_pais" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
          </div>
          <AvisoIdentidad identificacion={identificacion} idFicha={editando?.id} nombre={form.nombre} onUsarNombre={(n) => set("nombre", n)} />
        </>
      ),
    },
    {
      id: "contacto",
      titulo: "Contacto",
      contenido: (
        <PestanaContacto
          contacto={contacto}
          prefijo="co"
          idFicha={editando?.id}
          emailFicha={form.email}
          etiquetaEmailFicha="Email"
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: sus liquidaciones se envían al email de la ficha."
        />
      ),
    },
    { id: "personas", titulo: "Personas", contenido: <PestanaPersonas contacto={contacto} prefijo="co" idFicha={editando?.id} /> },
    {
      id: "comisiones",
      titulo: "Comisiones",
      contenido: (
        <PestanaComisiones form={form} clientes={opcionesClientes} familias={opcionesFamilias} onCambiar={setRegla} onAnadir={anadirRegla} onQuitar={quitarRegla} />
      ),
    },
    ...(editando
      ? [{
          id: "clientes",
          titulo: `Clientes${editando.numClientes ? ` (${editando.numClientes})` : ""}`,
          contenido: <PestanaClientes comercial={editando} comerciales={comerciales} onCambio={(n) => { setEditando((c) => (c ? { ...c, numClientes: n } : c)); onCambio(); }} />,
        },
        {
          id: "liquidaciones",
          titulo: "Liquidaciones",
          contenido: <PestanaLiquidaciones comercialId={editando.id} periodoInicial={periodoLiquidacion} onCambio={onCambio} />,
        }]
      : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="co_obs" ancho={6}>
            <textarea id="co_obs" rows={5} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="co" />}
        </div>
      ),
    },
  ];

  return (
    <>
      <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={onCerrar} acciones={baja.acciones}
        inicial={pestanas.some((p) => p.id === pestana) ? pestana : undefined} />
      {baja.dialogo}
    </>
  );
}

interface PestanaComisionesProps {
  form: FormularioComercial;
  clientes: Opcion[];
  familias: Opcion[];
  onCambiar: (clave: string, cambio: Partial<FilaComision>) => void;
  onAnadir: () => void;
  onQuitar: (clave: string) => void;
}

/** Comisiones particulares: por cliente, por familia (vale para sus subfamilias) o por cliente en una familia. */
function PestanaComisiones({ form, clientes, familias, onCambiar, onAnadir, onQuitar }: PestanaComisionesProps) {
  const general = form.comisionPorcentaje.trim() || "0";
  return (
    <>
      <p className="nota-campo">
        Gana la regla más concreta: cliente en la familia, después la del cliente y después la de la familia más cercana al artículo. Sin ninguna, la
        general ({general} %). El porcentaje queda fijado en cada línea de la factura al emitirla.
      </p>
      {form.comisiones.length === 0 ? (
        <p className="vacio-ficha">Sin comisiones particulares: todas sus ventas van a la comisión general.</p>
      ) : (
        <table className="tabla-ficha" aria-label="Comisiones particulares">
          <thead>
            <tr>
              <th>Cliente</th>
              <th>Familia de artículos</th>
              <th>Se aplica a</th>
              <th>Comisión (%)</th>
              <th />
            </tr>
          </thead>
          <tbody>
            {form.comisiones.map((r, i) => (
              <tr key={r.clave}>
                <td>
                  <SelectorMaestroEtiquetado etiqueta={`Cliente de la comisión ${i + 1}`} valor={r.clienteId} opciones={clientes} vacioTexto="Todos los clientes"
                    onCambio={(v) => onCambiar(r.clave, { clienteId: v })} />
                </td>
                <td>
                  <SelectorMaestroEtiquetado etiqueta={`Familia de la comisión ${i + 1}`} valor={r.familiaId} opciones={familias} vacioTexto="Todas las familias"
                    onCambio={(v) => onCambiar(r.clave, { familiaId: v })} />
                </td>
                <td>{ambitoRegla(r)}</td>
                <td>
                  <input aria-label={`Porcentaje de la comisión ${i + 1}`} inputMode="decimal" className="num" value={r.porcentaje}
                    onChange={(e) => onCambiar(r.clave, { porcentaje: e.target.value })} />
                </td>
                <td className="acciones-fila">
                  <button type="button" className="btn small ghost" aria-label={`Quitar la comisión ${i + 1}`} onClick={() => onQuitar(r.clave)}>Quitar</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={onAnadir}>+ Añadir comisión</button>
      </div>
    </>
  );
}

/** Desplegable de un maestro dentro de una tabla (sin etiqueta visible: la lleva en aria-label). */
function SelectorMaestroEtiquetado({ etiqueta, valor, opciones, vacioTexto, onCambio }: {
  etiqueta: string; valor: string; opciones: Opcion[]; vacioTexto: string; onCambio: (v: string) => void;
}) {
  const activas = opciones.filter((o) => o.activo !== false);
  const guardada = valor && !activas.some((o) => o.id === valor) ? opciones.find((o) => o.id === valor) : undefined;
  return (
    <select aria-label={etiqueta} value={valor} onChange={(e) => onCambio(e.target.value)}>
      <option value="">{vacioTexto}</option>
      {activas.map((o) => (
        <option key={o.id} value={o.id}>{o.codigo ? `${o.codigo} · ${o.nombre}` : o.nombre}</option>
      ))}
      {guardada && <option value={guardada.id}>{guardada.nombre} (de baja)</option>}
    </select>
  );
}

interface PestanaClientesProps {
  comercial: Comercial;
  comerciales: Opcion[];
  /** Tras un traspaso: cuántos clientes le quedan. */
  onCambio: (numClientes: number) => void;
}

/** Clientes que atiende el comercial y traspaso de todos o algunos a otro comercial (o a ninguno). */
function PestanaClientes({ comercial, comerciales, onCambio }: PestanaClientesProps) {
  const [lista, setLista] = useState<ClienteDeComercial[] | null>(null);
  const [error, setError] = useState("");
  const [marcados, setMarcados] = useState<Set<string>>(new Set());
  const [destino, setDestino] = useState("");
  const [confirmar, setConfirmar] = useState(false);
  const [hecho, setHecho] = useState("");
  const puedeTraspasar = sesion.tienePermiso("empresa.ajustes");

  const cargar = useCallback(() => {
    api.get<ClienteDeComercial[]>(`/comerciales/${comercial.id}/clientes`)
      .then((l) => { setLista(l ?? []); setMarcados(new Set()); })
      .catch((e: Error) => setError(e.message));
  }, [comercial.id]);
  useEffect(cargar, [cargar]);

  const destinos = useMemo(() => comerciales.filter((c) => c.activo !== false), [comerciales]);
  const nombreDestino = destinos.find((c) => c.id === destino)?.nombre;
  const cuantos = marcados.size || lista?.length || 0;
  const todos = !!lista && lista.length > 0 && marcados.size === lista.length;

  function alternar(id: string) {
    setMarcados((m) => {
      const n = new Set(m);
      if (n.has(id)) n.delete(id);
      else n.add(id);
      return n;
    });
  }

  async function traspasar() {
    const r = await api.post<{ clientes: number; destino: string | null }>(`/comerciales/${comercial.id}/traspasar-clientes`, {
      destinoId: destino || null,
      clienteIds: marcados.size ? [...marcados] : null,
    });
    setConfirmar(false);
    setHecho(`${r?.clientes ?? cuantos} ${(r?.clientes ?? cuantos) === 1 ? "cliente pasa" : "clientes pasan"} ${destino ? `a ${nombreDestino}` : "a no tener comercial"}.`);
    const quedan = (lista?.length ?? 0) - (r?.clientes ?? cuantos);
    onCambio(Math.max(0, quedan));
    cargar();
  }

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!lista) return <p className="muted">Cargando…</p>;
  return (
    <>
      {hecho && <div className="aviso" role="status">{hecho}</div>}
      {lista.length === 0 ? (
        <p className="vacio-ficha">No atiende a ningún cliente. Se le asignan desde la ficha de cada cliente (pestaña Comercial).</p>
      ) : (
        <>
          <table className="tabla-ficha" aria-label="Clientes del comercial">
            <thead>
              <tr>
                {puedeTraspasar && (
                  <th>
                    <input type="checkbox" aria-label="Marcar todos" checked={todos} onChange={() => setMarcados(todos ? new Set() : new Set(lista.map((c) => c.id)))} />
                  </th>
                )}
                <th>Código</th>
                <th>Cliente</th>
                <th>Población</th>
                <th>Estado</th>
              </tr>
            </thead>
            <tbody>
              {lista.map((c) => (
                <tr key={c.id}>
                  {puedeTraspasar && (
                    <td>
                      <input type="checkbox" aria-label={`Marcar ${c.nombre}`} checked={marcados.has(c.id)} onChange={() => alternar(c.id)} />
                    </td>
                  )}
                  <td className="mono">{c.codigo ?? "—"}</td>
                  <td>{c.nombreComercial || c.nombre}</td>
                  <td>{c.poblacion || "—"}</td>
                  <td>{c.activo ? "Activo" : <span className="pill err">De baja</span>}</td>
                </tr>
              ))}
            </tbody>
          </table>
          {puedeTraspasar && (
            <div className="pie-lista">
              <label htmlFor="co_destino">{marcados.size ? `Pasar los ${marcados.size} marcados a` : "Pasar todos a"}</label>
              <select id="co_destino" value={destino} onChange={(e) => setDestino(e.target.value)}>
                <option value="">Ningún comercial</option>
                {destinos.map((c) => (
                  <option key={c.id} value={c.id}>{c.codigo ? `${c.codigo} · ${c.nombre}` : c.nombre}</option>
                ))}
              </select>
              <button type="button" className="btn small secondary" onClick={() => { setHecho(""); setConfirmar(true); }}>Traspasar</button>
            </div>
          )}
        </>
      )}
      {confirmar && (
        <Confirmacion titulo="Traspasar clientes" textoAceptar="Traspasar" onAceptar={traspasar} onCancelar={() => setConfirmar(false)}>
          {cuantos} {cuantos === 1 ? "cliente pasará" : "clientes pasarán"} {destino ? `a ${nombreDestino}` : "a no tener comercial"}. Sus documentos nuevos
          llevarán ese comercial; las facturas ya emitidas no cambian.
        </Confirmacion>
      )}
    </>
  );
}
