import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, type Columna } from "../components/DataTable";
import { Campo, ErrorFicha, Ficha, SelectorMaestro, activos } from "../components/Ficha";
import { AvisoIdentidad, pestanaDeError, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaDirecciones, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { guardarBancosDeFicha, ibanPredeterminado, PestanaBancos, useBancosSujeto } from "../components/BancosSujeto";
import { provinciaAlCambiarCp } from "../lib/provincias";
import type { Opcion, Proveedor } from "../lib/tipos";

interface ClaveRetencion { codigo: string; nombre: string; modelo: number; }

/** Medio de pago habitual del proveedor (enum FormaPago de la API). */
const MEDIOS_PAGO: { valor: string; etiqueta: string }[] = [
  { valor: "NoIndicada", etiqueta: "Sin indicar" },
  { valor: "Transferencia", etiqueta: "Transferencia" },
  { valor: "Domiciliacion", etiqueta: "Domiciliación (recibo)" },
  { valor: "Efectivo", etiqueta: "Efectivo" },
  { valor: "Tarjeta", etiqueta: "Tarjeta" },
  { valor: "Pagare", etiqueta: "Pagaré" },
  { valor: "Confirming", etiqueta: "Confirming" },
  { valor: "Otro", etiqueta: "Otro" },
];

/** Todos los campos editables de la ficha (DatosProveedor), como texto para los controles. */
interface Formulario {
  codigo: string;
  nombre: string;
  nombreComercial: string;
  nifFiscal: string;
  nifIva: string;
  tipo: string;
  actividadNegocioId: string;
  esAcreedor: boolean;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  pais: string;
  email: string;
  formaPago: string;
  formaPagoDefectoId: string;
  limiteRiesgo: string;
  porcentajeIrpfDefecto: string;
  claveRetencion: string;
}

const vacio: Formulario = {
  codigo: "", nombre: "", nombreComercial: "", nifFiscal: "", nifIva: "", tipo: "", actividadNegocioId: "", esAcreedor: false,
  calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES", email: "",
  formaPago: "NoIndicada", formaPagoDefectoId: "", limiteRiesgo: "", porcentajeIrpfDefecto: "0", claveRetencion: "",
};

function desde(p: Proveedor): Formulario {
  return {
    codigo: p.codigo ?? "",
    nombre: p.nombre,
    nombreComercial: p.nombreComercial ?? "",
    nifFiscal: p.nifFiscal ?? "",
    nifIva: p.nifIva ?? "",
    tipo: p.tipo ?? "",
    actividadNegocioId: p.actividadNegocioId ?? "",
    esAcreedor: !!p.esAcreedor,
    calle: p.calle ?? "",
    codigoPostal: p.codigoPostal ?? "",
    poblacion: p.poblacion ?? "",
    provincia: p.provincia ?? "",
    pais: p.pais || "ES",
    email: p.email ?? "",
    formaPago: p.formaPago || "NoIndicada",
    formaPagoDefectoId: p.formaPagoDefectoId ?? "",
    limiteRiesgo: p.limiteRiesgo == null ? "" : String(p.limiteRiesgo),
    porcentajeIrpfDefecto: String(p.porcentajeIrpfDefecto ?? 0),
    claveRetencion: p.claveRetencion ?? "",
  };
}

const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const ref = (v: string) => (v === "" ? null : v);
const numero = (v: string) => Number(v.replace(",", "."));

/** Cuerpo de alta o modificación: todos los campos de la ficha (la API fusiona sobre lo guardado). */
function cuerpo(f: Formulario) {
  return {
    codigo: texto(f.codigo),
    nombre: f.nombre.trim(),
    nombreComercial: texto(f.nombreComercial),
    nifFiscal: texto(f.nifFiscal),
    nifIva: texto(f.nifIva),
    tipo: texto(f.tipo),
    actividadNegocioId: ref(f.actividadNegocioId),
    esAcreedor: f.esAcreedor,
    calle: texto(f.calle),
    codigoPostal: texto(f.codigoPostal),
    poblacion: texto(f.poblacion),
    provincia: texto(f.provincia),
    pais: texto(f.pais) ?? "ES",
    email: texto(f.email),
    formaPago: f.formaPago,
    formaPagoDefectoId: ref(f.formaPagoDefectoId),
    limiteRiesgo: f.limiteRiesgo.trim() === "" ? null : numero(f.limiteRiesgo),
    porcentajeIrpfDefecto: numero(f.porcentajeIrpfDefecto) || 0,
    claveRetencion: texto(f.claveRetencion),
  };
}

export function Proveedores() {
  const toast = useToast();
  const [proveedores, setProveedores] = useState<Proveedor[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [editando, setEditando] = useState<Proveedor | null>(null);
  const [abierta, setAbierta] = useState(false);
  const [form, setForm] = useState<Formulario>(vacio);
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [claves, setClaves] = useState<ClaveRetencion[]>([]);
  const [actividades, setActividades] = useState<Opcion[]>([]);
  const [formasPago, setFormasPago] = useState<Opcion[]>([]);
  const [tipos, setTipos] = useState<Opcion[]>([]);
  const [apertura, setApertura] = useState(0);

  const cargar = useCallback(() => {
    api.get<Proveedor[]>("/proveedores").then(setProveedores).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);
  useEffect(() => {
    const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((r) => r ?? []).catch(() => [] as T[]);
    lista<ClaveRetencion>("/impuestos/claves-retencion").then(setClaves);
    lista<Opcion>("/actividades").then(setActividades);
    lista<Opcion>("/formas-pago").then(setFormasPago);
    lista<Opcion>("/tipos-tercero").then((t) => setTipos(t.filter((x) => x.ambito !== "Cliente")));
  }, []);

  const identificacion = useIdentificacion(abierta ? form.nifFiscal : "", abierta ? form.nifIva : "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Teléfonos, emails, personas y direcciones son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujetoContacto = !abierta ? null : editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujetoContacto, apertura);
  const bancos = useBancosSujeto(sujetoContacto, apertura);

  const set = <K extends keyof Formulario>(campo: K, valor: Formulario[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));

  function abrirNuevo() {
    setForm(vacio);
    setEditando(null);
    setSiguienteCodigo("");
    api.get<{ codigo: string }>("/proveedores/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
    setApertura((a) => a + 1);
    setAbierta(true);
  }

  function abrirEdicion(p: Proveedor) {
    setForm(desde(p));
    setEditando(p);
    setApertura((a) => a + 1);
    setAbierta(true);
  }

  async function guardar() {
    if (!form.nombre.trim()) throw new ErrorFicha("Indica la razón social o el nombre y apellidos.", "datos");
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    const irpf = numero(form.porcentajeIrpfDefecto);
    if (Number.isNaN(irpf) || irpf < 0 || irpf > 60) throw new ErrorFicha("La retención de IRPF debe estar entre 0 y 60 %.", "fiscal");
    const riesgo = numero(form.limiteRiesgo);
    if (form.limiteRiesgo.trim() !== "" && (Number.isNaN(riesgo) || riesgo < 0)) throw new ErrorFicha("El límite de crédito debe ser un importe positivo.", "pago");
    const fallo = contacto.revisar();
    if (fallo) throw new ErrorFicha(fallo.mensaje, fallo.pestana);
    const falloBancos = bancos.revisar();
    if (falloBancos) throw new ErrorFicha(falloBancos.mensaje, falloBancos.pestana);

    // Las cuentas son del sujeto: al editar se guardan antes que la ficha (su IBAN para pagarle es la
    // cuenta predeterminada para pagos); en un alta, la ficha lleva ese IBAN y después se guardan todas.
    const mismoSujeto = !!editando && (editando.nifFiscal ?? "") === form.nifFiscal.trim() && (editando.nifIva ?? "") === form.nifIva.trim();
    if (editando && mismoSujeto) await guardarBancosDeFicha(bancos, editando.sujetoId);

    let guardado: Proveedor | undefined;
    try {
      guardado = editando
        ? await api.put<Proveedor>(`/proveedores/${editando.id}`, cuerpo(form))
        : await api.post<Proveedor>("/proveedores", { ...cuerpo(form), iban: ibanPredeterminado(bancos.filas, "pagos") });
    } catch (e) {
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar.";
      const pestana = pestanaDeError(mensaje);
      throw new ErrorFicha(mensaje, pestana === "comercial" ? "pago" : pestana);
    }
    if (!mismoSujeto) {
      await guardarBancosDeFicha(bancos, guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto, editando ? undefined : {
        que: "Proveedor",
        alFallar: () => {
          if (guardado?.id) setEditando(guardado);
          cargar();
        },
      });
    }
    try {
      await contacto.guardar(guardado?.sujetoId ?? editando?.sujetoId ?? sujetoContacto);
    } catch (e) {
      // La ficha ya está guardada: queda abierta (ya como existente) para corregir el contacto y volver a guardar.
      const mensaje = e instanceof Error ? e.message : "No se pudo guardar el contacto.";
      if (!editando && guardado?.id) setEditando(guardado);
      cargar();
      throw new ErrorFicha(editando ? mensaje : `Proveedor dado de alta, pero falta corregir su contacto: ${mensaje}`, pestanaDeError(mensaje, "contacto"));
    }
    setAbierta(false);
    toast(editando ? "Proveedor guardado." : "Proveedor dado de alta.", "ok");
    cargar();
  }

  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!proveedores || !q) return proveedores ?? [];
    return proveedores.filter((p) =>
      [p.codigo, p.nombre, p.nombreComercial, p.nifFiscal, p.nifIva, p.poblacion, p.email].some((v) => (v ?? "").toLowerCase().includes(q)),
    );
  }, [proveedores, busqueda]);

  const columnas: Columna<Proveedor>[] = [
    { clave: "codigo", titulo: "Código", render: (p) => (p.codigo ? <span className="mono">{p.codigo}</span> : "—") },
    { clave: "nombre", titulo: "Razón social", render: (p) => <strong>{p.nombre}</strong> },
    { clave: "comercial", titulo: "Nombre comercial", render: (p) => p.nombreComercial || "—" },
    { clave: "nif", titulo: "NIF", render: (p) => <span className="mono">{p.nifFiscal ?? p.nifIva ?? "—"}</span> },
    { clave: "pob", titulo: "Población", render: (p) => p.poblacion || "—" },
    { clave: "clase", titulo: "Clase", render: (p) => (p.esAcreedor ? <span className="pill">Acreedor</span> : <span className="pill">Proveedor</span>) },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (p) => (p.porcentajeIrpfDefecto ? `${p.porcentajeIrpfDefecto}% · ${p.claveRetencion ?? "G01"}` : "—") },
  ];

  const titulo = editando ? editando.nombreComercial || editando.nombre : form.esAcreedor ? "Nuevo acreedor" : "Nuevo proveedor";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">{editando.esAcreedor ? "Acreedor" : "Proveedor"} {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {editando.nombreComercial && <span>· {editando.nombre}</span>}
      {editando.activo === false && <span className="pill err">De baja</span>}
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
            <Campo etiqueta="Código" id="pr_codigo" ancho={1}>
              <input id="pr_codigo" inputMode="numeric" value={form.codigo} placeholder={siguienteCodigo} onChange={(e) => set("codigo", e.target.value)} />
            </Campo>
            <Campo etiqueta="Razón social o nombre y apellidos" id="pr_nombre" ancho={3}>
              <input id="pr_nombre" value={form.nombre} onChange={(e) => set("nombre", e.target.value)} />
            </Campo>
            <Campo etiqueta="Nombre comercial" id="pr_ncomercial">
              <input id="pr_ncomercial" value={form.nombreComercial} onChange={(e) => set("nombreComercial", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF" id="pr_nif" error={errorNif}>
              <input id="pr_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="NIF-IVA intracomunitario" id="pr_nifiva">
              <input id="pr_nifiva" className="mono" value={form.nifIva} onChange={(e) => set("nifIva", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="pr_pais_datos">
              <SelectorPais id="pr_pais_datos" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
            <Campo etiqueta="Tipo de proveedor" id="pr_tipo">
              <select id="pr_tipo" value={form.tipo} onChange={(e) => set("tipo", e.target.value)}>
                <option value="">Sin tipo</option>
                {activos(tipos).map((t) => (
                  <option key={t.id} value={t.nombre}>{t.nombre}</option>
                ))}
                {form.tipo && !activos(tipos).some((t) => t.nombre === form.tipo) && <option value={form.tipo}>{form.tipo}</option>}
              </select>
            </Campo>
            <Campo etiqueta="Actividad de negocio" id="pr_act">
              <SelectorMaestro id="pr_act" valor={form.actividadNegocioId} opciones={actividades} onCambio={(v) => set("actividadNegocioId", v)} vacioTexto="Todas las actividades" />
            </Campo>
            <Campo etiqueta="Domicilio" id="pr_calle" ancho={6}>
              <input id="pr_calle" value={form.calle} onChange={(e) => set("calle", e.target.value)} />
            </Campo>
            <Campo etiqueta="Código postal" id="pr_cp" ancho={1}>
              <input id="pr_cp" inputMode="numeric" value={form.codigoPostal} onChange={(e) => setCp(e.target.value)} />
            </Campo>
            <Campo etiqueta="Población" id="pr_pob" ancho={3}>
              <input id="pr_pob" value={form.poblacion} onChange={(e) => set("poblacion", e.target.value)} />
            </Campo>
            <Campo etiqueta="Provincia" id="pr_prov">
              <input id="pr_prov" value={form.provincia} onChange={(e) => set("provincia", e.target.value)} />
            </Campo>
            <div className="campo campo-casilla">
              <label className="casilla" htmlFor="pr_acreedor">
                <input id="pr_acreedor" type="checkbox" checked={form.esAcreedor} onChange={(e) => set("esAcreedor", e.target.checked)} />
                Acreedor (servicios y gastos)
              </label>
            </div>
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
          prefijo="pr"
          idFicha={editando?.id}
          emailFicha={form.email}
          etiquetaEmailFicha="Email"
          onEmailFicha={(v) => set("email", v)}
          sinEmails="Sin emails por documento: pedidos y avisos de pago se envían al email de la ficha."
        />
      ),
    },
    {
      id: "personas",
      titulo: "Personas",
      contenido: <PestanaPersonas contacto={contacto} prefijo="pr" idFicha={editando?.id} />,
    },
    {
      id: "direcciones",
      titulo: "Direcciones",
      contenido: (
        <PestanaDirecciones contacto={contacto} prefijo="pr" idFicha={editando?.id} sinDirecciones="Sin otras direcciones: se usa el domicilio de la ficha." />
      ),
    },
    {
      id: "pago",
      titulo: "Compra y pago",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Medio de pago" id="pr_medio" ancho={3}>
            <select id="pr_medio" value={form.formaPago} onChange={(e) => set("formaPago", e.target.value)}>
              {MEDIOS_PAGO.map((m) => (
                <option key={m.valor} value={m.valor}>{m.etiqueta}</option>
              ))}
            </select>
          </Campo>
          <Campo etiqueta="Forma de pago (vencimientos)" id="pr_fpago" ancho={3}>
            <SelectorMaestro id="pr_fpago" valor={form.formaPagoDefectoId} opciones={formasPago} onCambio={(v) => set("formaPagoDefectoId", v)} vacioTexto="La de la empresa" />
          </Campo>
          <Campo etiqueta="Límite de crédito concedido (€)" id="pr_riesgo" ancho={3}>
            <input id="pr_riesgo" inputMode="decimal" className="num" value={form.limiteRiesgo} placeholder="Sin límite" onChange={(e) => set("limiteRiesgo", e.target.value)} />
          </Campo>
        </div>
      ),
    },
    {
      id: "fiscal",
      titulo: "Fiscal",
      contenido: (
        <div className="rejilla">
          <Campo etiqueta="Retención IRPF por defecto (%)" id="pr_irpf">
            <input id="pr_irpf" inputMode="decimal" className="num" value={form.porcentajeIrpfDefecto} onChange={(e) => set("porcentajeIrpfDefecto", e.target.value)} />
          </Campo>
          <Campo etiqueta="Clave de retención" id="pr_clave" ancho={4}>
            <select id="pr_clave" value={form.claveRetencion} onChange={(e) => set("claveRetencion", e.target.value)}>
              <option value="">G01 · Actividades profesionales (por defecto)</option>
              {claves.map((c) => (<option key={c.codigo} value={c.codigo}>{c.codigo} · {c.nombre} (mod. {c.modelo})</option>))}
            </select>
          </Campo>
        </div>
      ),
    },
    {
      id: "bancos",
      titulo: "Bancos",
      contenido: (
        <PestanaBancos
          bancos={bancos}
          prefijo="pr"
          idFicha={editando?.id}
          uso="pagos"
          sinCuentas="Sin cuentas: no se le puede pagar por transferencia. Añade la cuenta en la que cobra."
        />
      ),
    },
  ];

  return (
    <div>
      <div className="cabecera-lista">
        <h1>Proveedores y acreedores</h1>
        <div className="acciones-lista">
          <input className="buscador" type="search" aria-label="Buscar proveedores" placeholder="Buscar por código, nombre, NIF o población" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
          <button className="btn small" onClick={abrirNuevo}>+ Nuevo proveedor</button>
        </div>
      </div>

      {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
      {proveedores === null && !error && <p className="muted">Cargando…</p>}

      {proveedores && (
        <div className="tarjeta-lista">
          <DataTable
            columnas={columnas}
            filas={filtrados}
            claveFila={(p) => p.id}
            onFila={abrirEdicion}
            vacio={busqueda ? "Ningún proveedor coincide con la búsqueda." : "Aún no hay proveedores. Crea el primero."}
          />
        </div>
      )}

      {abierta && <Ficha titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={() => setAbierta(false)} />}
    </div>
  );
}
