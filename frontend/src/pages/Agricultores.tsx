import { useCallback, useEffect, useMemo, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { Campo, ErrorFicha, Ficha, FichaEnPagina, SelectorMaestro } from "../components/Ficha";
import { AvisoIdentidad, pestanaDeError, SelectorPais, useIdentificacion } from "../components/IdentidadFiscal";
import { PestanaContacto, PestanaDirecciones, PestanaPersonas, useContactoSujeto } from "../components/ContactoSujeto";
import { guardarBancosDeFicha, ibanPredeterminado, PestanaBancos, useBancosSujeto } from "../components/BancosSujeto";
import { provinciaAlCambiarCp } from "../lib/provincias";
import type { Opcion } from "../lib/tipos";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";

/** Agricultor o socio tal como lo devuelve la API (su IBAN es el de su cuenta predeterminada para pagos). */
interface Agricultor {
  id: string;
  nombre: string;
  nombreComercial?: string | null;
  codigo: string | null;
  nifFiscal: string | null;
  email: string | null;
  calle: string;
  codigoPostal: string;
  poblacion: string;
  provincia: string;
  pais: string;
  porcentajeIrpfDefecto: number;
  iban: string | null;
  esSocio: boolean;
  numeroSocio: string | null;
  fechaAlta: string | null;
  actividadNegocioId: string | null;
  activo: boolean;
  sujetoId?: string | null;
}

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
  porcentajeIrpfDefecto: string;
  esSocio: boolean;
  numeroSocio: string;
  fechaAlta: string;
  actividadNegocioId: string;
  activo: boolean;
}

const vacio: Formulario = {
  codigo: "", nombre: "", nombreComercial: "", nifFiscal: "", email: "", calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES",
  porcentajeIrpfDefecto: "0", esSocio: false, numeroSocio: "", fechaAlta: "", actividadNegocioId: "", activo: true,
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
    porcentajeIrpfDefecto: String(a.porcentajeIrpfDefecto ?? 0),
    esSocio: a.esSocio,
    numeroSocio: a.numeroSocio ?? "",
    fechaAlta: a.fechaAlta ?? "",
    actividadNegocioId: a.actividadNegocioId ?? "",
    activo: a.activo !== false,
  };
}

const texto = (v: string) => (v.trim() === "" ? null : v.trim());
const numero = (v: string) => Number(v.replace(",", "."));

/** Cuerpo de alta o modificación: todos los campos de la ficha (la API fusiona sobre lo guardado). */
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
    porcentajeIrpfDefecto: numero(f.porcentajeIrpfDefecto) || 0,
    esSocio: f.esSocio,
    numeroSocio: f.esSocio ? texto(f.numeroSocio) : null,
    fechaAlta: texto(f.fechaAlta),
    actividadNegocioId: f.actividadNegocioId === "" ? null : f.actividadNegocioId,
    activo: f.activo,
  };
}

export function Agricultores() {
  const toast = useToast();
  const [lista, setLista] = useState<Agricultor[] | null>(null);
  const [error, setError] = useState("");
  const [busqueda, setBusqueda] = useState("");
  const [editando, setEditando] = useState<Agricultor | null>(null);
  const [form, setForm] = useState<Formulario>(vacio);
  const [siguienteCodigo, setSiguienteCodigo] = useState("");
  const [actividades, setActividades] = useState<Opcion[]>([]);

  const cargar = useCallback(() => {
    api.get<Agricultor[]>("/agricultores").then(setLista).catch((e: Error) => setError(e.message));
  }, []);
  useEffect(cargar, [cargar]);

  // La ficha se abre a página completa con su dirección (/agricultores/{id}, /agricultores/nuevo).
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(lista, {
    cargar: (id) => api.get<Agricultor>(`/agricultores/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const abierta = ficha !== null;
  const apertura = ficha?.apertura ?? 0;
  // Cada apertura parte del registro elegido (o vacía en un alta), ya en el primer pintado de la ficha.
  const [aperturaCargada, setAperturaCargada] = useState(0);
  if (ficha && ficha.apertura !== aperturaCargada) {
    setAperturaCargada(ficha.apertura);
    setForm(ficha.registro ? desde(ficha.registro) : vacio);
    setEditando(ficha.registro);
    setSiguienteCodigo("");
  }
  const esAlta = !!ficha && !ficha.registro;
  useEffect(() => {
    if (!esAlta) return;
    api.get<{ codigo: string }>("/agricultores/siguiente-codigo").then((r) => setSiguienteCodigo(r?.codigo ?? "")).catch(() => setSiguienteCodigo(""));
  }, [esAlta, apertura]);

  useEffect(() => {
    api.get<Opcion[]>("/actividades").then((r) => setActividades(r ?? [])).catch(() => setActividades([]));
  }, []);

  const identificacion = useIdentificacion(abierta ? form.nifFiscal : "", "", form.pais);
  const errorNif = identificacion && !identificacion.valido ? identificacion.mensaje : null;
  // Contacto y cuentas son del sujeto: el de la ficha o, en un alta, el que ya tiene ese NIF.
  const sujeto = !abierta ? null : editando ? editando.sujetoId : identificacion?.valido ? identificacion.sujeto?.id : null;
  const contacto = useContactoSujeto(sujeto, apertura);
  const bancos = useBancosSujeto(sujeto, apertura);

  const set = <K extends keyof Formulario>(campo: K, valor: Formulario[K]) => setForm((f) => ({ ...f, [campo]: valor }));
  const setCp = (cp: string) => setForm((f) => ({ ...f, codigoPostal: cp, provincia: provinciaAlCambiarCp(cp, f.codigoPostal, f.provincia, f.pais) }));

  const abrirNuevo = () => abrir(null);
  const abrirEdicion = (a: Agricultor) => abrir(a);

  async function guardar() {
    if (!form.nombre.trim()) throw new ErrorFicha("Indica el nombre y apellidos o la razón social.", "datos");
    if (errorNif) throw new ErrorFicha(errorNif, "datos");
    const irpf = numero(form.porcentajeIrpfDefecto);
    if (Number.isNaN(irpf) || irpf < 0 || irpf > 60) throw new ErrorFicha("La retención de IRPF debe estar entre 0 y 60 %.", "datos");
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
      throw new ErrorFicha(mensaje, pestanaDeError(mensaje));
    }
    const alta = editando
      ? undefined
      : {
          que: "Agricultor",
          alFallar: () => {
            if (guardado?.id) setEditando(guardado);
            cargar();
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
    cerrar();
    toast(editando ? "Agricultor guardado." : "Agricultor dado de alta.", "ok");
    cargar();
  }

  const filtrados = useMemo(() => {
    const q = busqueda.trim().toLowerCase();
    if (!lista || !q) return lista ?? [];
    return lista.filter((a) => [a.codigo, a.nombre, a.nombreComercial, a.nifFiscal, a.numeroSocio, a.poblacion, a.email].some((v) => (v ?? "").toLowerCase().includes(q)));
  }, [lista, busqueda]);

  const columnas: Columna<Agricultor>[] = [
    { clave: "codigo", titulo: "Código", render: (a) => (a.codigo ? <span className="mono">{a.codigo}</span> : "—") },
    { clave: "nombre", titulo: "Nombre", render: (a) => <strong>{a.nombre}</strong> },
    { clave: "comercial", titulo: "Explotación", render: (a) => a.nombreComercial || "—" },
    { clave: "nif", titulo: "NIF", render: (a) => <span className="mono">{a.nifFiscal ?? "—"}</span> },
    { clave: "pob", titulo: "Población", render: (a) => a.poblacion || "—" },
    { clave: "socio", titulo: "Socio", valor: (a) => (a.esSocio ? a.numeroSocio || "Socio" : null), render: (a) => (a.esSocio ? <span className="pill ok">Socio {a.numeroSocio ?? ""}</span> : "—") },
    { clave: "irpf", titulo: "IRPF", numerica: true, render: (a) => (a.porcentajeIrpfDefecto ? `${a.porcentajeIrpfDefecto}%` : "—") },
    { clave: "estado", titulo: "Estado", filtro: "opciones", render: (a) => (a.activo === false ? <span className="pill err">De baja</span> : <span className="pill ok">Activo</span>) },
  ];
  // Orden y filtros de la tabla: se conservan al abrir una ficha y marcan el anterior y el siguiente.
  const tabla = useTabla(columnas, filtrados);

  const titulo = editando ? editando.nombreComercial || editando.nombre : "Nuevo agricultor";
  const subtitulo = editando ? (
    <>
      {editando.codigo && <span className="mono">Agricultor {editando.codigo}</span>}
      {editando.nifFiscal && <span className="mono">· {editando.nifFiscal}</span>}
      {editando.esSocio && <span className="pill ok">Socio {editando.numeroSocio ?? ""}</span>}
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
              <input id="ag_nif" className="mono" value={form.nifFiscal} aria-invalid={!!errorNif} onChange={(e) => set("nifFiscal", e.target.value)} />
            </Campo>
            <Campo etiqueta="País" id="ag_pais">
              <SelectorPais id="ag_pais" valor={form.pais} onCambio={(v) => set("pais", v)} />
            </Campo>
            <Campo etiqueta="Retención de IRPF (%)" id="ag_irpf">
              <input id="ag_irpf" inputMode="decimal" className="num" value={form.porcentajeIrpfDefecto} onChange={(e) => set("porcentajeIrpfDefecto", e.target.value)} />
            </Campo>
            <Campo etiqueta="Domicilio" id="ag_calle" ancho={6}>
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
            <Campo etiqueta="Actividad de negocio" id="ag_act" ancho={3}>
              <SelectorMaestro id="ag_act" valor={form.actividadNegocioId} opciones={actividades} onCambio={(v) => set("actividadNegocioId", v)} vacioTexto="Todas las actividades" />
            </Campo>
            <div className="campo campo-casilla ancho-3">
              <label className="casilla" htmlFor="ag_activo">
                <input id="ag_activo" type="checkbox" checked={form.activo} onChange={(e) => set("activo", e.target.checked)} />
                Activo
              </label>
            </div>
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
        </div>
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
  ];

  return (
    <>
      <RutaFicha base="/agricultores" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <Ficha key={ficha.apertura} titulo={titulo} subtitulo={subtitulo} pestanas={pestanas} onGuardar={guardar} onCerrar={cerrar} inicial={ficha.consulta.get("pestana") ?? undefined} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Agricultores y socios</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar agricultores" placeholder="Buscar" value={busqueda} onChange={(e) => setBusqueda(e.target.value)} />
              <button className="btn small" onClick={abrirNuevo}>+ Nuevo agricultor</button>
            </div>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}

          {lista && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["agricultor", "agricultores"]}
                claveFila={(a) => a.id}
                onFila={abrirEdicion}
                vacio={busqueda ? "Ningún agricultor coincide con la búsqueda." : "Aún no hay agricultores ni socios. Da de alta el primero."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
