import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { AvisoIdentidad, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { Confirmacion, SeccionRegistro, useBajaTercero } from "../components/BajaTercero";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { proponerAcreedor } from "../lib/acreedores";
import { fecha } from "../lib/format";
import {
  conductorVacio, cuerpoTransportista, ErrorTransportista, formularioDe, formularioVacio, nombreTipoTransportista, normalizarMatricula,
  pestanaTransportista, TIPOS_TRANSPORTISTA, TIPOS_VEHICULO, vehiculoVacio,
  type FilaConductor, type FilaVehiculo, type FormularioTransportista, type TipoTransportista, type TipoVehiculo, type Transportista,
  type UsoTransportista,
} from "../lib/transportistas";
import type { DescripcionTipoAcreedor, Opcion } from "../lib/tipos";

interface Props {
  /** El transportista a editar; null para darlo de alta. */
  transportista: Transportista | null;
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra; el transportista como quedó y el mensaje para el usuario. */
  onGuardado: (transportista: Transportista | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta: hay que refrescar la lista. */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/** Carga útil de una fila en edición (MMA menos tara), si las dos son números. */
function cargaUtil(v: FilaVehiculo): string {
  const tara = Number(v.taraKg.replace(/\./g, ""));
  const mma = Number(v.mmaKg.replace(/\./g, ""));
  if (!v.taraKg.trim() || !v.mmaKg.trim() || Number.isNaN(tara) || Number.isNaN(mma) || mma < tara) return "—";
  return `${(mma - tara).toLocaleString("es-ES")} kg`;
}

/**
 * Ficha de un transportista (agencia, transporte por carretera o medios propios): datos e identidad (sujeto), acreedor
 * que factura los portes, contacto y personas, vehículos y conductores (para la carta de porte), rutas y terceros que
 * lo usan (con traspaso) y notas.
 */
export function FichaTransportista({ transportista, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<Transportista | null>(transportista);
  const [form, setForm] = useState<FormularioTransportista>(() => (transportista ? formularioDe(transportista) : formularioVacio()));
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [acreedores, setAcreedores] = useState<Opcion[]>([]);
  const [otros, setOtros] = useState<Opcion[]>([]);
  const [tipoAcreedor, setTipoAcreedor] = useState<DescripcionTipoAcreedor | null>(null);
  const [avisoAcreedor, setAvisoAcreedor] = useState<{ texto: string; error: boolean } | null>(null);
  const [creandoAcreedor, setCreandoAcreedor] = useState(false);

  useEffect(() => {
    if (transportista) return;
    api.get<{ codigo: string }>("/transportistas/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
  }, [transportista]);
  useEffect(() => {
    const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => r ?? []).catch(() => [] as T[]);
    lista<Opcion>("/proveedores?clase=acreedor&incluirInactivos=true").then(setAcreedores);
    lista<Transportista>("/transportistas").then((l) =>
      setOtros(l.filter((t) => t.id !== transportista?.id).map((t) => ({ id: t.id, nombre: t.nombre, codigo: t.codigo, activo: t.activo }))),
    );
    lista<DescripcionTipoAcreedor>("/proveedores/tipos-acreedor").then((t) => setTipoAcreedor(t.find((x) => x.tipo === "Transportista") ?? null));
  }, [transportista?.id]);

  const identificacion = useIdentificacion(form.nifFiscal, "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Teléfonos, emails y personas son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujetoContacto = editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujetoContacto, 1);
  const baja = useBajaTercero({
    recurso: "transportistas",
    articulo: "el transportista",
    tercero: editando,
    onEstado: setEditando,
    onEliminado: (mensaje) => onGuardado(undefined, mensaje),
    onCambio,
  });

  const set = <K extends keyof FormularioTransportista>(campo: K, valor: FormularioTransportista[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));
  function setTipo(tipo: TipoTransportista) {
    setForm((f) => ({ ...f, tipo, proveedorId: tipo === "Propio" ? "" : f.proveedorId }));
    setAvisoAcreedor(null);
  }

  // Ficha de acreedor del mismo NIF (mismo sujeto) que aún no se ha enlazado: se propone usarla.
  const acreedorDelNif = identificacion?.valido ? identificacion.roles.find((r) => r.rol === "acreedor") : undefined;

  /** Da de alta su ficha de acreedor (tipo transportista, con la propuesta fiscal según su NIF) y la enlaza. */
  async function crearAcreedor() {
    if (!form.nombre.trim()) {
      setAvisoAcreedor({ texto: "Escribe antes la razón social del transportista.", error: true });
      return;
    }
    setCreandoAcreedor(true);
    try {
      const fiscal = tipoAcreedor ? proponerAcreedor(tipoAcreedor, form.nifFiscal) : null;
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
        tipoAcreedor: "Transportista",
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

  // Vehículos y conductores.
  const setVehiculo = (clave: string, cambio: Partial<FilaVehiculo>) =>
    setForm((f) => ({ ...f, vehiculos: f.vehiculos.map((v) => (v.clave === clave ? { ...v, ...cambio } : v)) }));
  const setConductor = (clave: string, cambio: Partial<FilaConductor>) =>
    setForm((f) => ({ ...f, conductores: f.conductores.map((c) => (c.clave === clave ? { ...c, ...cambio } : c)) }));

  async function guardar() {
    let datos: ReturnType<typeof cuerpoTransportista>;
    try {
      datos = cuerpoTransportista(form);
    } catch (e) {
      if (e instanceof ErrorTransportista) throw new ErrorFicha(e.message, e.pestana);
      throw e;
    }
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    const fallo = contacto.revisar();
    if (fallo) throw new ErrorFicha(fallo.mensaje, fallo.pestana);

    let guardado: Transportista | undefined;
    try {
      guardado = editando ? await api.put<Transportista>(`/transportistas/${editando.id}`, datos) : await api.post<Transportista>("/transportistas", datos);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaTransportista(mensaje));
    }
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto);
    } catch (e) {
      // La ficha ya está guardada: queda abierta (ya como existente) para corregir el contacto y volver a guardar.
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      if (!editando && guardado?.id) {
        setEditando(guardado);
        setForm(formularioDe(guardado));
      }
      onCambio();
      throw new ErrorFicha(editando ? mensaje : `Transportista dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaTransportista(mensaje));
    }
    onGuardado(guardado ?? editando ?? undefined, editando ? "Transportista guardado." : "Transportista dado de alta.");
  }

  const titulo = editando ? editando.nombre : "Nuevo transportista";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">Transportista {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      <span>· {nombreTipoTransportista(editando.tipo)}</span>
      {editando.activo === false && <span className="pill err">{editando.fechaBaja ? `De baja desde ${fecha(editando.fechaBaja)}` : "De baja"}</span>}
    </>
  ) : siguienteCodigo ? (
    <span className="mono">Código {form.codigo.trim() || siguienteCodigo}</span>
  ) : undefined;

  const usos = editando ? editando.rutas + editando.clientes + editando.proveedores : 0;
  const pestanas = [
    {
      id: "datos",
      titulo: "Datos",
      conError: !!errorNif,
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Código" id="tr_codigo" ancho={1}>
              <input id="tr_codigo" className="mono" maxLength={20} value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Razón social o nombre" id="tr_nombre" ancho={3}>
              <input id="tr_nombre" maxLength={150} value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="tr_nif" error={errorNif}>
              <input id="tr_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="Clase" id="tr_tipo">
              <select id="tr_tipo" value={form.tipo} title={TIPOS_TRANSPORTISTA.find((t) => t.valor === form.tipo)?.ayuda}
                onChange={(e) => setTipo(e.target.value as TipoTransportista)}>
                {TIPOS_TRANSPORTISTA.map((t) => (
                  <option key={t.valor} value={t.valor}>{t.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta="Autorización de transporte" id="tr_aut">
              <input id="tr_aut" className="mono" maxLength={30} value={form.autorizacion} onChange={(e) => set("autorizacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Teléfono de tráfico" id="tr_tel">
              <input id="tr_tel" type="tel" maxLength={30} value={form.telefono} onChange={(e) => set("telefono", e.target.value)} />
            </Campo>
            {form.tipo !== "Propio" && (
              <>
                <Campo etiqueta="Factura los portes como" id="tr_acreedor" ancho={3}>
                  <SelectorMaestro id="tr_acreedor" valor={form.proveedorId} opciones={acreedores} onCambio={(v) => { set("proveedorId", v); setAvisoAcreedor(null); }}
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
            <h3 className="seccion-ficha">Domicilio</h3>
            <Campo etiqueta="Dirección" id="tr_calle" ancho={6}>
              <input id="tr_calle" value={form.calle} onChange={(e) => set("calle", e.target.value)} />
            </Campo>
            <Campo etiqueta="Código postal" id="tr_cp" ancho={1}>
              <input id="tr_cp" inputMode="numeric" value={form.codigoPostal} onChange={(e) => setCp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Población" id="tr_pob" ancho={2}>
              <input id="tr_pob" value={form.poblacion} onChange={(e) => set("poblacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Provincia" id="tr_prov">
              <input id="tr_prov" value={form.provincia} onChange={(e) => set("provincia", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="tr_pais" ancho={1}>
              <SelectorPais id="tr_pais" valor={form.pais} onCambio={(v) => set("pais", v)} />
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
          prefijo="tr"
          idFicha={editando?.id}
          emailFicha={form.email}
          etiquetaEmailFicha="Email de tráfico"
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: los encargos y las cartas de porte se envían al email de tráfico."
        />
      ),
    },
    { id: "personas", titulo: "Personas", contenido: <PestanaPersonas contacto={contacto} prefijo="tr" idFicha={editando?.id} /> },
    {
      id: "vehiculos",
      titulo: `Vehículos${form.vehiculos.length ? ` (${form.vehiculos.length})` : ""}`,
      contenido: (
        <PestanaVehiculos
          vehiculos={form.vehiculos}
          onCambiar={setVehiculo}
          onAnadir={(tipo) => setForm((f) => ({ ...f, vehiculos: [...f.vehiculos, vehiculoVacio(tipo)] }))}
          onQuitar={(clave) => setForm((f) => ({ ...f, vehiculos: f.vehiculos.filter((v) => v.clave !== clave) }))}
        />
      ),
    },
    {
      id: "conductores",
      titulo: `Conductores${form.conductores.length ? ` (${form.conductores.length})` : ""}`,
      contenido: (
        <PestanaConductores
          conductores={form.conductores}
          onCambiar={setConductor}
          onAnadir={() => setForm((f) => ({ ...f, conductores: [...f.conductores, conductorVacio()] }))}
          onQuitar={(clave) => setForm((f) => ({ ...f, conductores: f.conductores.filter((c) => c.clave !== clave) }))}
        />
      ),
    },
    ...(editando
      ? [{
          id: "uso",
          titulo: `Rutas y clientes${usos ? ` (${usos})` : ""}`,
          contenido: (
            <PestanaUso
              transportista={editando}
              otros={otros}
              onCambio={() => {
                api.get<Transportista>(`/transportistas/${editando.id}`).then((t) => t && setEditando((e) => (e ? { ...e, rutas: t.rutas, clientes: t.clientes, proveedores: t.proveedores } : e))).catch(() => undefined);
                onCambio();
              }}
            />
          ),
        }]
      : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="tr_obs" ancho={6}>
            <textarea id="tr_obs" rows={5} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="tr" />}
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

interface PestanaVehiculosProps {
  vehiculos: FilaVehiculo[];
  onCambiar: (clave: string, cambio: Partial<FilaVehiculo>) => void;
  onAnadir: (tipo: TipoVehiculo) => void;
  onQuitar: (clave: string) => void;
}

/** Flota del transportista: matrícula, clase, marca y modelo, tara y MMA (con la carga útil), frigorífico, equipo ADR y si sigue en uso. */
function PestanaVehiculos({ vehiculos, onCambiar, onAnadir, onQuitar }: PestanaVehiculosProps) {
  return (
    <>
      {vehiculos.length === 0 ? (
        <p className="vacio-ficha">Sin vehículos. Añade los camiones, tractoras y remolques que salen en sus cartas de porte.</p>
      ) : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-flota" aria-label="Vehículos">
            <thead>
              <tr>
                <th>Matrícula</th>
                <th>Clase</th>
                <th>Marca y modelo</th>
                <th className="num">Tara (kg)</th>
                <th className="num">MMA (kg)</th>
                <th className="num">Carga útil</th>
                <th className="col-marca">Frigorífico</th>
                <th className="col-marca" title="Lleva el equipo del ADR">ADR</th>
                <th className="col-marca">En uso</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {vehiculos.map((v, i) => (
                <tr key={v.clave}>
                  <td data-titulo="Matrícula">
                    <input aria-label={`Matrícula del vehículo ${i + 1}`} className="mono" maxLength={14} size={10} value={v.matricula}
                      onChange={(e) => onCambiar(v.clave, { matricula: e.target.value })}
                      onBlur={(e) => onCambiar(v.clave, { matricula: normalizarMatricula(e.target.value) })} />
                  </td>
                  <td data-titulo="Clase">
                    <select aria-label={`Clase del vehículo ${i + 1}`} value={v.tipo} onChange={(e) => onCambiar(v.clave, { tipo: e.target.value as TipoVehiculo })}>
                      {TIPOS_VEHICULO.map((t) => (
                        <option key={t.valor} value={t.valor}>{t.nombre}</option>
                      ))}
                    </select>
                  </td>
                  <td className="col-texto" data-titulo="Marca y modelo">
                    <input aria-label={`Marca y modelo del vehículo ${i + 1}`} maxLength={80} value={v.marcaModelo} onChange={(e) => onCambiar(v.clave, { marcaModelo: e.target.value })} />
                  </td>
                  <td data-titulo="Tara (kg)">
                    <input aria-label={`Tara del vehículo ${i + 1}`} inputMode="numeric" className="num" size={7} value={v.taraKg} onChange={(e) => onCambiar(v.clave, { taraKg: e.target.value })} />
                  </td>
                  <td data-titulo="MMA (kg)">
                    <input aria-label={`MMA del vehículo ${i + 1}`} inputMode="numeric" className="num" size={7} value={v.mmaKg} onChange={(e) => onCambiar(v.clave, { mmaKg: e.target.value })} />
                  </td>
                  <td className="num" data-titulo="Carga útil">{cargaUtil(v)}</td>
                  <td className="col-marca" data-titulo="Frigorífico">
                    <input type="checkbox" aria-label={`Vehículo ${i + 1} frigorífico`} checked={v.refrigerado} onChange={(e) => onCambiar(v.clave, { refrigerado: e.target.checked })} />
                  </td>
                  <td className="col-marca" data-titulo="Equipo ADR">
                    <input type="checkbox" aria-label={`Vehículo ${i + 1} con equipo ADR`} checked={v.equipoAdr} onChange={(e) => onCambiar(v.clave, { equipoAdr: e.target.checked })} />
                  </td>
                  <td className="col-marca" data-titulo="En uso">
                    <input type="checkbox" aria-label={`Vehículo ${i + 1} en uso`} checked={v.activo} onChange={(e) => onCambiar(v.clave, { activo: e.target.checked })} />
                  </td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small ghost" aria-label={`Quitar el vehículo ${i + 1}`} onClick={() => onQuitar(v.clave)}>Quitar</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={() => onAnadir("Rigido")}>+ Añadir vehículo</button>
        <button type="button" className="btn small ghost" onClick={() => onAnadir("Semirremolque")}>+ Añadir remolque</button>
      </div>
    </>
  );
}

interface PestanaConductoresProps {
  conductores: FilaConductor[];
  onCambiar: (clave: string, cambio: Partial<FilaConductor>) => void;
  onAnadir: () => void;
  onQuitar: (clave: string) => void;
}

/** Conductores del transportista: nombre, DNI/NIE o pasaporte (los españoles se validan), teléfono, permisos y certificado ADR. */
function PestanaConductores({ conductores, onCambiar, onAnadir, onQuitar }: PestanaConductoresProps) {
  return (
    <>
      {conductores.length === 0 ? (
        <p className="vacio-ficha">Sin conductores. Añádelos para elegirlos en la carta de porte.</p>
      ) : (
        <div className="tabla-desplazable">
          <table className="tabla-ficha tabla-flota" aria-label="Conductores">
            <thead>
              <tr>
                <th>Nombre y apellidos</th>
                <th>DNI, NIE o pasaporte</th>
                <th>Teléfono</th>
                <th>Permiso y CAP</th>
                <th>Certificado ADR hasta</th>
                <th className="col-marca">En activo</th>
                <th />
              </tr>
            </thead>
            <tbody>
              {conductores.map((c, i) => (
                <tr key={c.clave}>
                  <td className="col-texto" data-titulo="Nombre y apellidos">
                    <input aria-label={`Nombre del conductor ${i + 1}`} maxLength={120} value={c.nombre} onChange={(e) => onCambiar(c.clave, { nombre: e.target.value })} />
                  </td>
                  <td data-titulo="DNI, NIE o pasaporte">
                    <input aria-label={`Documento del conductor ${i + 1}`} className="mono" maxLength={20} size={12} value={c.documento}
                      onChange={(e) => onCambiar(c.clave, { documento: e.target.value })} />
                  </td>
                  <td data-titulo="Teléfono">
                    <input aria-label={`Teléfono del conductor ${i + 1}`} type="tel" maxLength={30} size={12} value={c.telefono} onChange={(e) => onCambiar(c.clave, { telefono: e.target.value })} />
                  </td>
                  <td data-titulo="Permiso y CAP">
                    <input aria-label={`Permiso del conductor ${i + 1}`} maxLength={20} size={12} value={c.permiso} onChange={(e) => onCambiar(c.clave, { permiso: e.target.value })} />
                  </td>
                  <td data-titulo="Certificado ADR hasta">
                    <input aria-label={`Certificado ADR del conductor ${i + 1}`} type="date" value={c.adrHasta} onChange={(e) => onCambiar(c.clave, { adrHasta: e.target.value })} />
                  </td>
                  <td className="col-marca" data-titulo="En activo">
                    <input type="checkbox" aria-label={`Conductor ${i + 1} en activo`} checked={c.activo} onChange={(e) => onCambiar(c.clave, { activo: e.target.checked })} />
                  </td>
                  <td className="acciones-fila">
                    <button type="button" className="btn small ghost" aria-label={`Quitar el conductor ${i + 1}`} onClick={() => onQuitar(c.clave)}>Quitar</button>
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={onAnadir}>+ Añadir conductor</button>
      </div>
    </>
  );
}

interface PestanaUsoProps {
  transportista: Transportista;
  otros: Opcion[];
  /** Tras un traspaso: la ficha y la lista refrescan sus cuentas. */
  onCambio: () => void;
}

/** Rutas que cubre y clientes y proveedores que lo tienen como habitual, con el traspaso de todo a otro transportista. */
function PestanaUso({ transportista, otros, onCambio }: PestanaUsoProps) {
  const [uso, setUso] = useState<UsoTransportista | null>(null);
  const [error, setError] = useState("");
  const [destino, setDestino] = useState("");
  const [confirmar, setConfirmar] = useState(false);
  const [hecho, setHecho] = useState("");
  const puedeTraspasar = sesion.tienePermiso("empresa.ajustes");

  const cargar = useCallback(() => {
    api.get<UsoTransportista>(`/transportistas/${transportista.id}/uso`).then((u) => setUso(u ?? { rutas: [], clientes: [], proveedores: [] })).catch((e: Error) => setError(e.message));
  }, [transportista.id]);
  useEffect(cargar, [cargar]);

  const destinos = useMemo(() => otros.filter((o) => o.activo !== false), [otros]);
  const nombreDestino = destinos.find((o) => o.id === destino)?.nombre;
  const total = uso ? uso.rutas.length + uso.clientes.length + uso.proveedores.length : 0;

  async function traspasar() {
    const r = await api.post<{ rutas: number; clientes: number; proveedores: number }>(`/transportistas/${transportista.id}/traspasar`, { destinoId: destino || null });
    setConfirmar(false);
    const partes = [
      r?.rutas ? `${r.rutas} ${r.rutas === 1 ? "ruta" : "rutas"}` : "",
      r?.clientes ? `${r.clientes} ${r.clientes === 1 ? "cliente" : "clientes"}` : "",
      r?.proveedores ? `${r.proveedores} ${r.proveedores === 1 ? "proveedor" : "proveedores"}` : "",
    ].filter(Boolean);
    setHecho(`${partes.join(", ")} ${destino ? `pasan a ${nombreDestino}` : "se quedan sin transportista"}.`);
    onCambio();
    cargar();
  }

  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!uso) return <p className="muted">Cargando…</p>;
  return (
    <>
      {hecho && <div className="aviso" role="status">{hecho}</div>}
      {total === 0 ? (
        <p className="vacio-ficha">No cubre ninguna ruta ni es el habitual de ningún cliente o proveedor.</p>
      ) : (
        <>
          {uso.rutas.length > 0 && (
            <>
              <h3 className="seccion-ficha">Rutas de reparto que cubre</h3>
              <table className="tabla-ficha" aria-label="Rutas que cubre">
                <thead>
                  <tr><th>Código</th><th>Ruta</th><th>Días de reparto</th><th>Estado</th></tr>
                </thead>
                <tbody>
                  {uso.rutas.map((r) => (
                    <tr key={r.id}>
                      <td className="mono">{r.codigo ?? "—"}</td>
                      <td>{r.nombre}</td>
                      <td>{r.diasTexto || "—"}</td>
                      <td>{r.activa ? "Activa" : <span className="pill err">Desactivada</span>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </>
          )}
          {[
            { titulo: "Clientes que lo tienen como habitual", lista: uso.clientes },
            { titulo: "Proveedores que lo tienen como habitual", lista: uso.proveedores },
          ].filter((g) => g.lista.length > 0).map((g) => (
            <div key={g.titulo}>
              <h3 className="seccion-ficha">{g.titulo}</h3>
              <table className="tabla-ficha" aria-label={g.titulo}>
                <thead>
                  <tr><th>Código</th><th>Nombre</th><th>Población</th><th>Estado</th></tr>
                </thead>
                <tbody>
                  {g.lista.map((t) => (
                    <tr key={t.id}>
                      <td className="mono">{t.codigo ?? "—"}</td>
                      <td>{t.nombre}</td>
                      <td>{t.poblacion || "—"}</td>
                      <td>{t.activo ? "Activo" : <span className="pill err">De baja</span>}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ))}
          {puedeTraspasar && (
            <div className="pie-lista">
              <label htmlFor="tr_destino">Pasar todo a</label>
              <select id="tr_destino" value={destino} onChange={(e) => setDestino(e.target.value)}>
                <option value="">Ningún transportista</option>
                {destinos.map((o) => (
                  <option key={o.id} value={o.id}>{o.codigo ? `${o.codigo} · ${o.nombre}` : o.nombre}</option>
                ))}
              </select>
              <button type="button" className="btn small secondary" onClick={() => { setHecho(""); setConfirmar(true); }}>Traspasar</button>
            </div>
          )}
        </>
      )}
      {confirmar && (
        <Confirmacion titulo="Traspasar rutas y habituales" textoAceptar="Traspasar" onAceptar={traspasar} onCancelar={() => setConfirmar(false)}>
          Sus rutas y los clientes y proveedores que lo tienen como habitual {destino ? `pasarán a ${nombreDestino}` : "se quedarán sin transportista"}. Los
          documentos ya hechos no cambian.
        </Confirmacion>
      )}
    </>
  );
}
