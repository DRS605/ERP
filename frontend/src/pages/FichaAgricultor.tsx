import { useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { Campo, ErrorFicha, Ficha, SelectorMaestro } from "../components/Ficha";
import { AvisoIdentidad, pestanaDeError, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaDirecciones, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { guardarBancosDeFicha, ibanPredeterminado, PestanaBancos, useBancosSujeto } from "../components/BancosSujeto";
import { SeccionRegistro, useBajaTercero } from "../components/BajaTercero";
import { ComprasAgricultor } from "../components/ComprasAgricultor";
import { provinciaAlCambiarCp } from "../lib/provincias";
import { useTiposIvaEmpresa } from "../lib/regimenIva";
import { fecha } from "../lib/format";
import { sesion } from "../lib/sesion";
import {
  CLAVES_AGRARIAS, clasesIvaAgricultor, excluidoDelReagp, fueraDelTerritorioReagp, impuestoPropuesto, porcentajeDeClave, REGIMENES_AGRICULTOR,
  type Agricultor, type RegimenAgricultor,
} from "../lib/agricultores";
import type { Opcion } from "../lib/tipos";

/** Todos los campos editables de la ficha (DatosAgricultor), como texto para los controles. */
interface Formulario {
  codigo: string;
  nombre: string;
  nombreComercial: string;
  nifFiscal: string;
  email: string;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  pais: string;
  actividadNegocioId: string;
  esSocio: boolean;
  numeroSocio: string;
  fechaAlta: string;
  fechaBajaSocio: string;
  regimen: RegimenAgricultor;
  codigoImpuesto: string;
  porcentajeIrpfDefecto: string;
  claveRetencion: string;
  autofacturacionDesde: string;
  observaciones: string;
}

const vacio: Formulario = {
  codigo: "", nombre: "", nombreComercial: "", nifFiscal: "", email: "", calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES",
  actividadNegocioId: "", esSocio: false, numeroSocio: "", fechaAlta: "", fechaBajaSocio: "",
  regimen: "Reagp", codigoImpuesto: "", porcentajeIrpfDefecto: "0", claveRetencion: "", autofacturacionDesde: "", observaciones: "",
};

function desde(a: Agricultor): Formulario {
  return {
    codigo: a.codigo ?? "",
    nombre: a.nombre,
    nombreComercial: a.nombreComercial ?? "",
    nifFiscal: a.nifFiscal ?? "",
    email: a.email ?? "",
    calle: a.calle ?? "",
    codigoPostal: a.codigoPostal ?? "",
    poblacion: a.poblacion ?? "",
    provincia: a.provincia ?? "",
    pais: a.pais || "ES",
    actividadNegocioId: a.actividadNegocioId ?? "",
    esSocio: a.esSocio,
    numeroSocio: a.numeroSocio ?? "",
    fechaAlta: a.fechaAlta ?? "",
    fechaBajaSocio: a.fechaBajaSocio ?? "",
    regimen: a.regimen ?? "Reagp",
    codigoImpuesto: a.codigoImpuesto ?? "",
    porcentajeIrpfDefecto: String(a.porcentajeIrpfDefecto ?? 0),
    claveRetencion: a.claveRetencion ?? "",
    autofacturacionDesde: a.autofacturacionDesde ?? "",
    observaciones: a.observaciones ?? "",
  };
}

const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const numero = (v: string) => Number(v.replace(",", "."));

/**
 * Cuerpo de alta o modificación: todos los campos de la ficha (la API fusiona sobre lo guardado). El estado (alta o
 * baja) no va: se cambia con las acciones de la ficha.
 */
function cuerpo(f: Formulario) {
  return {
    codigo: texto(f.codigo),
    nombre: f.nombre.trim(),
    nombreComercial: texto(f.nombreComercial),
    nifFiscal: texto(f.nifFiscal),
    email: texto(f.email),
    calle: texto(f.calle),
    codigoPostal: texto(f.codigoPostal),
    poblacion: texto(f.poblacion),
    provincia: texto(f.provincia),
    pais: texto(f.pais) ?? "ES",
    actividadNegocioId: f.actividadNegocioId === "" ? null : f.actividadNegocioId,
    esSocio: f.esSocio,
    numeroSocio: f.esSocio ? texto(f.numeroSocio) : null,
    fechaAlta: texto(f.fechaAlta),
    fechaBajaSocio: texto(f.fechaBajaSocio),
    regimen: f.regimen,
    codigoImpuesto: texto(f.codigoImpuesto),
    porcentajeIrpfDefecto: numero(f.porcentajeIrpfDefecto) || 0,
    claveRetencion: texto(f.claveRetencion),
    // El acuerdo de autofacturación solo cuenta en el régimen general (en el REAGP siempre se le expide el recibo).
    autofacturacionDesde: f.regimen === "General" ? texto(f.autofacturacionDesde) : null,
    observaciones: texto(f.observaciones),
  };
}

/** Pestaña de un error de la API, con las propias del agricultor (Socio y Notas). */
function pestanaDelError(mensaje: string): string {
  const m = mensaje.toLowerCase();
  if (m.includes("como socio")) return "socio";
  if (m.startsWith("las notas")) return "notas";
  if (m.includes("iva ordinario") || m.includes("compensación")) return "fiscal";
  return pestanaDeError(mensaje);
}

interface Props {
  /** El agricultor a editar; null para darlo de alta. */
  agricultor: Agricultor | null;
  onCerrar: () => void;
  /** Guardado o eliminado: la ficha se cierra; el agricultor como quedó y el mensaje para el usuario. */
  onGuardado: (agricultor: Agricultor | undefined, mensaje: string) => void;
  /** Algo quedó guardado aunque la ficha siga abierta (baja, ficha de proveedor, un alta con un fallo después). */
  onCambio: () => void;
  /** Pestaña con la que se abre. */
  pestana?: string;
}

/** Ficha de un agricultor o socio: la de la lista y la que abre la interfaz clásica (ruta /ficha/agricultor). */
export function FichaAgricultor({ agricultor, onCerrar, onGuardado, onCambio, pestana }: Props) {
  const [editando, setEditando] = useState<Agricultor | null>(agricultor);
  const [form, setForm] = useState<Formulario>(() => (agricultor ? desde(agricultor) : vacio));
  // En un alta el régimen sigue al NIF (sociedad, cooperativa o SAT: general) hasta que se elige a mano.
  const [regimenElegido, setRegimenElegido] = useState(!!agricultor);
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [actividades, setActividades] = useState<Opcion[]>([]);
  const [compra, setCompra] = useState<{ texto: string; error: boolean } | null>(null);
  const [proveedorElegido, setProveedorElegido] = useState("");
  const [vinculando, setVinculando] = useState(false);
  const tiposIva = useTiposIvaEmpresa(true);

  useEffect(() => {
    if (agricultor) return;
    api.get<{ codigo: string }>("/agricultores/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
  }, [agricultor]);
  useEffect(() => {
    api.get<Opcion[]>("/actividades").then((r) => setActividades(r ?? [])).catch(() => setActividades([]));
  }, []);

  const identificacion = useIdentificacion(form.nifFiscal, "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Contacto y cuentas son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujeto = editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujeto, 1);
  const bancos = useBancosSujeto(sujeto, 1);
  const baja = useBajaTercero({
    recurso: "agricultores",
    articulo: "el agricultor",
    tercero: editando,
    onEstado: setEditando,
    onEliminado: (mensaje) => onGuardado(undefined, mensaje),
    onCambio,
  });

  const set = <K extends keyof Formulario>(campo: K, valor: Formulario[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));
  function setNif(nif: string) {
    setForm((f) => {
      if (regimenElegido) return { ...f, nifFiscal: nif };
      const regimen: RegimenAgricultor = excluidoDelReagp(nif) ? "General" : "Reagp";
      return { ...f, nifFiscal: nif, regimen, codigoImpuesto: regimen === f.regimen ? f.codigoImpuesto : "" };
    });
  }
  // Al cambiar de régimen, el impuesto vuelve al que se propone para él (si el de antes no le vale).
  function setRegimen(regimen: RegimenAgricultor) {
    setRegimenElegido(true);
    setForm((f) => {
      const actual = tiposIva.find((t) => t.codigo === f.codigoImpuesto);
      const vale = actual && clasesIvaAgricultor(regimen).includes(actual.clase);
      return { ...f, regimen, codigoImpuesto: vale ? f.codigoImpuesto : "" };
    });
  }
  // Elegir la clave propone su porcentaje (1 % en módulos y porcino/avicultura; 2 % en el resto).
  function setClave(clave: string) {
    setForm((f) => ({ ...f, claveRetencion: clave, porcentajeIrpfDefecto: clave ? String(porcentajeDeClave(clave)) : f.porcentajeIrpfDefecto }));
  }

  const impuestos = useMemo(() => {
    const clases = clasesIvaAgricultor(form.regimen);
    return tiposIva.filter((t) => t.activo && clases.includes(t.clase));
  }, [tiposIva, form.regimen]);
  const propuesto = impuestoPropuesto(form.regimen);
  const irpf = numero(form.porcentajeIrpfDefecto);
  const errorRegimen =
    form.regimen !== "Reagp"
      ? null
      : excluidoDelReagp(form.nifFiscal)
        ? "Las sociedades, cooperativas y SAT no pueden estar en el REAGP: ponlo en régimen general."
        : fueraDelTerritorioReagp(form.pais, form.codigoPostal)
          ? "El REAGP es de la península y Baleares: con este domicilio va en régimen general."
          : null;

  async function guardar() {
    if (!form.nombre.trim()) throw new ErrorFicha("Indica el nombre y apellidos o la razón social.", "datos");
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    if (errorRegimen) throw new ErrorFicha(errorRegimen, "fiscal");
    if (Number.isNaN(irpf) || irpf < 0 || irpf > 60) throw new ErrorFicha("La retención de IRPF debe estar entre 0 y 60 %.", "fiscal");
    if (form.fechaAlta && form.fechaBajaSocio && form.fechaBajaSocio < form.fechaAlta) {
      throw new ErrorFicha("La baja como socio no puede ser anterior a su fecha de alta.", "socio");
    }
    const fallo = contacto.revisar();
    if (fallo) throw new ErrorFicha(fallo.mensaje, fallo.pestana);
    const falloBancos = bancos.revisar();
    if (falloBancos) throw new ErrorFicha(falloBancos.mensaje, falloBancos.pestana);

    // Las cuentas se guardan antes que la ficha al editar (su IBAN es la cuenta predeterminada para pagos);
    // en un alta, la ficha lleva ese IBAN y después se guardan todas.
    const mismoSujeto = !!editando && (editando.nifFiscal ?? "") === form.nifFiscal.trim();
    if (editando && mismoSujeto) await guardarBancosDeFicha(bancos, editando.sujetoId);

    let guardado: Agricultor | undefined;
    try {
      guardado = editando
        ? await api.put<Agricultor>(`/agricultores/${editando.id}`, cuerpo(form))
        : await api.post<Agricultor>("/agricultores", { ...cuerpo(form), iban: ibanPredeterminado(bancos.filas, "pagos") });
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      throw new ErrorFicha(mensaje, pestanaDelError(mensaje));
    }
    const alta = editando
      ? undefined
      : {
          que: "Agricultor",
          alFallar: () => {
            if (guardado?.id) setEditando(guardado);
            onCambio();
          },
        };
    if (!mismoSujeto) await guardarBancosDeFicha(bancos, guardado?.sujetoId ?? editando?.sujetoId ?? sujeto, alta);
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujeto);
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      alta?.alFallar();
      throw new ErrorFicha(editando ? mensaje : `Agricultor dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaDeError(mensaje, "contacto"));
    }
    onGuardado(guardado ?? editando ?? undefined, editando ? "Agricultor guardado." : "Agricultor dado de alta.");
  }

  // Fichas de proveedor de su NIF con las que se le puede comprar (las de otro agricultor las rechaza la API).
  const proveedoresDelNif = (identificacion?.valido ? identificacion.roles : []).filter((r) => r.rol === "proveedor");
  const puedeGestionar = sesion.tienePermiso("gasto.gestionar");

  async function vincular(proveedorId: string | null) {
    if (!editando) return;
    setVinculando(true);
    setCompra(null);
    try {
      const r = await api.post<Agricultor>(`/agricultores/${editando.id}/proveedor`, proveedorId ? { proveedorId } : {});
      setEditando(r);
      setCompra({ texto: `Se le compra con la ficha de proveedor ${r.proveedorCodigo ?? ""}: su régimen, IVA y retención se llevan desde aquí.`, error: false });
      onCambio();
    } catch (e) {
      setCompra({ texto: e instanceof Error ? e.message : "No se pudo asignar la ficha de proveedor.", error: true });
    } finally {
      setVinculando(false);
    }
  }

  async function desvincular() {
    if (!editando) return;
    setVinculando(true);
    setCompra(null);
    try {
      setEditando(await api.del<Agricultor>(`/agricultores/${editando.id}/proveedor`));
      setCompra({ texto: "Ya no se le compra con esa ficha: su parte fiscal vuelve a editarse en el proveedor.", error: false });
      onCambio();
    } catch (e) {
      setCompra({ texto: e instanceof Error ? e.message : "No se pudo soltar la ficha de proveedor.", error: true });
    } finally {
      setVinculando(false);
    }
  }

  const titulo = editando ? editando.nombreComercial || editando.nombre : "Nuevo agricultor";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">Agricultor {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {editando.nombreComercial && <span>· {editando.nombre}</span>}
      {editando.esSocio && <span className="pill ok">Socio {editando.numeroSocio ?? ""}</span>}
      <span className="pill">{editando.regimen === "General" ? "Régimen general" : "REAGP"}</span>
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
            <Campo etiqueta="Código" id="ag_codigo" ancho={1}>
              <input id="ag_codigo" inputMode="numeric" value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre y apellidos o razón social" id="ag_nombre" ancho={3}>
              <input id="ag_nombre" value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="Explotación o nombre comercial" id="ag_ncomercial">
              <input id="ag_ncomercial" value={form.nombreComercial} onChange={(e) => set("nombreComercial", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="ag_nif" error={errorNif}>
              <input id="ag_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => setNif(e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="ag_pais">
              <SelectorPais id="ag_pais" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
            <Campo etiqueta="Actividad de negocio" id="ag_act">
              <SelectorMaestro id="ag_act" valor={form.actividadNegocioId} opciones={actividades} onCambio={(v) => set("actividadNegocioId", v)} vacioTexto="Todas las actividades" />
            </Campo>
            <h3 className="seccion-ficha">Domicilio</h3>
            <Campo etiqueta="Dirección" id="ag_calle" ancho={6}>
              <input id="ag_calle" value={form.calle} onChange={(e) => set("calle", e.target.value)} />
            </Campo>
            <Campo etiqueta="Código postal" id="ag_cp" ancho={1}>
              <input id="ag_cp" inputMode="numeric" value={form.codigoPostal} onChange={(e) => setCp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Población" id="ag_pob" ancho={3}>
              <input id="ag_pob" value={form.poblacion} onChange={(e) => set("poblacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Provincia" id="ag_prov">
              <input id="ag_prov" value={form.provincia} onChange={(e) => set("provincia", e.target.value)} />
            </Campo>
          </div>
          <AvisoIdentidad identificacion={identificacion} idFicha={editando?.id} nombre={form.nombre} onUsarNombre={(n) => set("nombre", n)} />
        </>
      ),
    },
    {
      id: "socio",
      titulo: "Socio",
      contenido: (
        <div className="rejilla">
          <div className="campo campo-casilla ancho-3">
            <label className="casilla" htmlFor="ag_essocio">
              <input id="ag_essocio" type="checkbox" checked={form.esSocio} onChange={(e) => set("esSocio", e.target.checked)} />
              Es socio de la cooperativa
            </label>
          </div>
          <Campo etiqueta="Número de socio" id="ag_socio">
            <input id="ag_socio" className="mono" disabled={!form.esSocio} value={form.numeroSocio} onChange={(e) => set("numeroSocio", e.target.value)} />
          </Campo>
          <Campo etiqueta="Fecha de alta" id="ag_falta">
            <input id="ag_falta" type="date" value={form.fechaAlta} onChange={(e) => set("fechaAlta", e.target.value)} />
          </Campo>
          <Campo etiqueta="Baja como socio" id="ag_fbajasocio">
            <input id="ag_fbajasocio" type="date" value={form.fechaBajaSocio} min={form.fechaAlta || undefined} onChange={(e) => set("fechaBajaSocio", e.target.value)} />
          </Campo>
        </div>
      ),
    },
    {
      id: "fiscal",
      titulo: "Fiscal",
      conError: !!errorRegimen,
      contenido: (
        <>
          <div className="rejilla">
            <Campo etiqueta="Régimen de IVA" id="ag_regimen" ancho={3} error={errorRegimen}>
              <select id="ag_regimen" value={form.regimen} aria-invalid={!!errorRegimen} onChange={(e) => setRegimen(e.target.value as RegimenAgricultor)}>
                {REGIMENES_AGRICULTOR.map((r) => (
                  <option key={r.valor} value={r.valor}>{r.nombre}</option>
                ))}
              </select>
            </Campo>
            <Campo etiqueta={form.regimen === "Reagp" ? "Compensación" : "IVA de lo que vende"} id="ag_impuesto" ancho={3}>
              <select id="ag_impuesto" value={form.codigoImpuesto} onChange={(e) => set("codigoImpuesto", e.target.value)}>
                <option value="">{`El de su régimen (${propuesto})`}</option>
                {impuestos.map((t) => (
                  <option key={t.codigo} value={t.codigo}>{t.codigo} · {t.nombre}</option>
                ))}
                {form.codigoImpuesto && !impuestos.some((t) => t.codigo === form.codigoImpuesto) && (
                  <option value={form.codigoImpuesto}>{form.codigoImpuesto}</option>
                )}
              </select>
            </Campo>
            <Campo etiqueta="Retención de IRPF (%)" id="ag_irpf">
              <input id="ag_irpf" inputMode="decimal" className="num" value={form.porcentajeIrpfDefecto} onChange={(e) => set("porcentajeIrpfDefecto", e.target.value)} />
            </Campo>
            <Campo etiqueta="Clave de retención (190)" id="ag_clave" ancho={4}>
              <select id="ag_clave" value={form.claveRetencion} onChange={(e) => setClave(e.target.value)}>
                <option value="">{irpf > 0 ? "H01 · Actividad agrícola o ganadera (por defecto)" : "Sin retención"}</option>
                {CLAVES_AGRARIAS.map((c) => (
                  <option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre} ({c.porcentaje} %)</option>
                ))}
              </select>
            </Campo>
            {form.regimen === "General" && (
              <Campo etiqueta="Autofacturación desde" id="ag_autofac">
                <input id="ag_autofac" type="date" value={form.autofacturacionDesde} onChange={(e) => set("autofacturacionDesde", e.target.value)} />
              </Campo>
            )}
            {editando && (
              <>
                <h3 className="seccion-ficha">Se le compra con</h3>
                {editando.proveedorId ? (
                  <>
                    <Campo etiqueta="Ficha de proveedor" id="ag_proveedor" ancho={3}>
                      <input id="ag_proveedor" readOnly value={[editando.proveedorCodigo, editando.proveedorNombre].filter(Boolean).join(" · ")} />
                    </Campo>
                    <div className="campo ancho-3 campo-casilla">
                      {editando.proveedorActivo === false && <span className="pill err">De baja</span>}
                      {puedeGestionar && (
                        <button type="button" className="btn small terciario" onClick={desvincular} disabled={vinculando}>
                          Dejar de usar esta ficha
                        </button>
                      )}
                    </div>
                  </>
                ) : proveedoresDelNif.length > 1 ? (
                  <>
                    <Campo etiqueta="Ficha de proveedor de su NIF" id="ag_proveedor_elegir" ancho={3}>
                      <select id="ag_proveedor_elegir" value={proveedorElegido} onChange={(e) => setProveedorElegido(e.target.value)}>
                        <option value="">Elige una</option>
                        {proveedoresDelNif.map((p) => (
                          <option key={p.id} value={p.id}>{[p.codigo, p.nombreComercial || p.nombre].filter(Boolean).join(" · ")}{p.activo ? "" : " (de baja)"}</option>
                        ))}
                      </select>
                    </Campo>
                    {puedeGestionar && (
                      <div className="campo ancho-3 campo-casilla">
                        <button type="button" className="btn small secondary" onClick={() => vincular(proveedorElegido)} disabled={vinculando || !proveedorElegido}>
                          Comprarle con esta ficha
                        </button>
                      </div>
                    )}
                  </>
                ) : (
                  puedeGestionar && (
                    <div className="campo ancho-6 campo-casilla">
                      <button type="button" className="btn small secondary" onClick={() => vincular(proveedoresDelNif[0]?.id ?? null)} disabled={vinculando}>
                        {vinculando
                          ? "Asignando…"
                          : proveedoresDelNif.length === 1
                            ? `Comprarle con su ficha de proveedor ${proveedoresDelNif[0].codigo ?? ""}`
                            : "Crear su ficha de proveedor"}
                      </button>
                    </div>
                  )
                )}
                {compra && (
                  <div className="campo ancho-6">
                    <div className={compra.error ? "aviso error" : "aviso"} role={compra.error ? "alert" : "status"}>{compra.texto}</div>
                  </div>
                )}
              </>
            )}
          </div>
        </>
      ),
    },
    {
      id: "contacto",
      titulo: "Contacto",
      contenido: (
        <PestanaContacto
          contacto={contacto}
          prefijo="ag"
          idFicha={editando?.id}
          emailFicha={form.email}
          etiquetaEmailFicha="Email"
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: las liquidaciones y avisos de pago se envían al email de la ficha."
        />
      ),
    },
    {
      id: "personas",
      titulo: "Personas",
      contenido: <PestanaPersonas contacto={contacto} prefijo="ag" idFicha={editando?.id} />,
    },
    {
      id: "direcciones",
      titulo: "Direcciones",
      contenido: (
        <PestanaDirecciones contacto={contacto} prefijo="ag" idFicha={editando?.id} sinDirecciones="Sin otras direcciones: se usa el domicilio de la ficha." />
      ),
    },
    {
      id: "bancos",
      titulo: "Bancos",
      contenido: (
        <PestanaBancos
          bancos={bancos}
          prefijo="ag"
          idFicha={editando?.id}
          uso="pagos"
          sinCuentas="Sin cuentas: no se le pueden pagar las liquidaciones por transferencia. Añade la cuenta en la que cobra."
        />
      ),
    },
    ...(editando?.proveedorId && sesion.tienePermiso("gasto.leer")
      ? [
          {
            id: "compras",
            titulo: editando.regimen === "General" ? "Compras" : "Recibos",
            contenido: <ComprasAgricultor proveedorId={editando.proveedorId} reagp={editando.regimen !== "General"} />,
          },
        ]
      : []),
    {
      id: "notas",
      titulo: "Notas",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Observaciones internas" id="ag_obs" ancho={6}>
            <textarea id="ag_obs" rows={5} maxLength={2000} value={form.observaciones} onChange={(e) => set("observaciones", e.target.value)} />
          </Campo>
          {editando && <SeccionRegistro tercero={editando} prefijo="ag" />}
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
