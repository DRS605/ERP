import { useCallback, useEffect, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { provinciaAlCambiarCp } from "../lib/provincias";
import type { Opcion } from "../lib/tipos";
import { Campo, SelectorMaestro } from "./Ficha";
import { SelectorPais, type RolSujeto } from "./IdentidadFiscal";

// Contacto de un tercero (T2): lo que comparten todas las fichas de un mismo NIF —teléfonos y web,
// emails por documento, personas de contacto y direcciones— y que se guarda de una vez en su sujeto.

export type UsoCorreo = "General" | "Facturas" | "Presupuestos" | "Pedidos" | "Albaranes" | "Pagos";
export type UsoDireccion = "Envio" | "Facturacion" | "Fiscal" | "Otra";

export const USOS_CORREO: { valor: UsoCorreo; nombre: string }[] = [
  { valor: "General", nombre: "Todo (general)" },
  { valor: "Facturas", nombre: "Facturas" },
  { valor: "Presupuestos", nombre: "Presupuestos" },
  { valor: "Pedidos", nombre: "Pedidos" },
  { valor: "Albaranes", nombre: "Albaranes" },
  { valor: "Pagos", nombre: "Pagos y recibos" },
];

export const USOS_DIRECCION: { valor: UsoDireccion; nombre: string }[] = [
  { valor: "Envio", nombre: "Envío" },
  { valor: "Facturacion", nombre: "Facturación" },
  { valor: "Fiscal", nombre: "Fiscal" },
  { valor: "Otra", nombre: "Otra" },
];

const nombreUsoDireccion = (u: UsoDireccion) => USOS_DIRECCION.find((x) => x.valor === u)?.nombre ?? u;

/** Consentimiento de comunicaciones comerciales (art. 21 LSSI). */
export type Comunicaciones = "SinIndicar" | "Acepta" | "Rechaza";

export const COMUNICACIONES: { valor: Comunicaciones; nombre: string }[] = [
  { valor: "SinIndicar", nombre: "Sin indicar" },
  { valor: "Acepta", nombre: "Acepta" },
  { valor: "Rechaza", nombre: "No acepta" },
];

/** Fecha de hoy (local) como en un campo de fecha. */
const hoyIso = () => {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
};

/** Respuesta de GET/PUT /sujetos/{id}/contactabilidad. */
export interface Contactabilidad {
  sujetoId: string;
  telefono: string | null;
  movil: string | null;
  fax: string | null;
  web: string | null;
  emails: { id: string; email: string; uso: UsoCorreo; descripcion: string | null }[];
  contactos: {
    id: string; nombre: string; cargo: string | null; departamento: string | null; telefono: string | null; movil: string | null;
    email: string | null; principal: boolean; notas: string | null;
  }[];
  direcciones: {
    id: string; uso: UsoDireccion; nombre: string | null; calle: string; codigoPostal: string; poblacion: string; provincia: string; pais: string;
    predeterminada: boolean; contacto: string | null; telefono: string | null; observaciones: string | null; resumen?: string;
    zonaRepartoId?: string | null;
  }[];
  fichas: RolSujeto[];
  comunicaciones?: { estado: Comunicaciones; fecha: string | null; origen: string | null };
}

interface FilaEmail { clave: string; id?: string; email: string; uso: UsoCorreo; descripcion: string }
interface FilaPersona {
  clave: string; id?: string; nombre: string; cargo: string; departamento: string; telefono: string; movil: string; email: string; notas: string; principal: boolean;
}
interface FilaDireccion {
  clave: string; id?: string; uso: UsoDireccion; nombre: string; calle: string; codigoPostal: string; poblacion: string; provincia: string; pais: string;
  contacto: string; telefono: string; observaciones: string; predeterminada: boolean;
  /** Zona o ruta de reparto (solo en las de envío). */
  zonaRepartoId: string;
}

/** Bloque editable de contacto (textos para los controles; las filas nuevas no tienen id). */
export interface BloqueContacto {
  telefono: string;
  movil: string;
  fax: string;
  web: string;
  emails: FilaEmail[];
  personas: FilaPersona[];
  direcciones: FilaDireccion[];
  /** Si acepta comunicaciones comerciales, desde qué fecha y cómo consta. */
  comunicaciones: Comunicaciones;
  fechaComunicaciones: string;
  origenComunicaciones: string;
}

let contador = 0;
const nuevaClave = () => `n${++contador}`;
const s = (v: string | null | undefined) => v ?? "";
const t = (v: string) => (v.trim() === "" ? null : v.trim());

export const bloqueVacio = (): BloqueContacto => ({
  telefono: "", movil: "", fax: "", web: "", emails: [], personas: [], direcciones: [],
  comunicaciones: "SinIndicar", fechaComunicaciones: "", origenComunicaciones: "",
});

export function bloqueDesde(c: Contactabilidad): BloqueContacto {
  return {
    telefono: s(c.telefono),
    movil: s(c.movil),
    fax: s(c.fax),
    web: s(c.web),
    emails: (c.emails ?? []).map((e) => ({ clave: e.id, id: e.id, email: e.email, uso: e.uso, descripcion: s(e.descripcion) })),
    personas: (c.contactos ?? []).map((p) => ({
      clave: p.id, id: p.id, nombre: p.nombre, cargo: s(p.cargo), departamento: s(p.departamento), telefono: s(p.telefono), movil: s(p.movil),
      email: s(p.email), notas: s(p.notas), principal: p.principal,
    })),
    direcciones: (c.direcciones ?? []).map((d) => ({
      clave: d.id, id: d.id, uso: d.uso, nombre: s(d.nombre), calle: d.calle, codigoPostal: d.codigoPostal, poblacion: d.poblacion, provincia: d.provincia,
      pais: d.pais || "ES", contacto: s(d.contacto), telefono: s(d.telefono), observaciones: s(d.observaciones), predeterminada: d.predeterminada,
      zonaRepartoId: s(d.zonaRepartoId),
    })),
    comunicaciones: c.comunicaciones?.estado ?? "SinIndicar",
    fechaComunicaciones: s(c.comunicaciones?.fecha),
    origenComunicaciones: s(c.comunicaciones?.origen),
  };
}

/** Cuerpo de PUT /sujetos/{id}/contactabilidad: cada lista es el estado final (con id se modifica, sin id se crea). */
export function cuerpoContacto(b: BloqueContacto) {
  return {
    telefono: t(b.telefono),
    movil: t(b.movil),
    fax: t(b.fax),
    web: t(b.web),
    emails: b.emails
      .filter((e) => e.email.trim() !== "")
      .map((e) => ({ id: e.id ?? null, email: e.email.trim(), uso: e.uso, descripcion: t(e.descripcion) })),
    contactos: b.personas.map((p) => ({
      id: p.id ?? null, nombre: p.nombre.trim(), cargo: t(p.cargo), departamento: t(p.departamento), telefono: t(p.telefono), movil: t(p.movil),
      email: t(p.email), notas: t(p.notas), principal: p.principal,
    })),
    direcciones: b.direcciones.map((d) => ({
      id: d.id ?? null, uso: d.uso, nombre: t(d.nombre), calle: t(d.calle), codigoPostal: t(d.codigoPostal), poblacion: t(d.poblacion),
      provincia: t(d.provincia), pais: t(d.pais) ?? "ES", contacto: t(d.contacto), telefono: t(d.telefono), observaciones: t(d.observaciones),
      predeterminada: d.predeterminada,
      // Solo las direcciones de envío van en una ruta.
      zonaRepartoId: d.uso === "Envio" ? d.zonaRepartoId || null : null,
    })),
    comunicaciones:
      b.comunicaciones === "SinIndicar"
        ? { estado: "SinIndicar", fecha: null, origen: null }
        : { estado: b.comunicaciones, fecha: t(b.fechaComunicaciones), origen: t(b.origenComunicaciones) },
  };
}

/**
 * Añade a lo que ya tiene un sujeto lo que se ha escrito en la ficha sin saber que era suyo (alta con un
 * NIF que ya existía, o cambio de NIF): los elementos nuevos se suman, nada de lo suyo se borra, y los
 * teléfonos y la web escritos sustituyen a los que tenía.
 */
export function fusionar(existente: BloqueContacto, local: BloqueContacto): BloqueContacto {
  const hayPrincipal = existente.personas.some((p) => p.principal);
  const predeterminadas = new Set(existente.direcciones.filter((d) => d.predeterminada).map((d) => d.uso));
  return {
    telefono: local.telefono.trim() || existente.telefono,
    movil: local.movil.trim() || existente.movil,
    fax: local.fax.trim() || existente.fax,
    web: local.web.trim() || existente.web,
    emails: [...existente.emails, ...local.emails.filter((e) => !e.id)],
    personas: [...existente.personas, ...local.personas.filter((p) => !p.id).map((p) => (hayPrincipal ? { ...p, principal: false } : p))],
    direcciones: [
      ...existente.direcciones,
      ...local.direcciones.filter((d) => !d.id).map((d) => (predeterminadas.has(d.uso) ? { ...d, predeterminada: false } : d)),
    ],
    // Lo que se haya indicado en la ficha manda; sin indicar, se queda lo que ya tenía.
    ...(local.comunicaciones === "SinIndicar"
      ? { comunicaciones: existente.comunicaciones, fechaComunicaciones: existente.fechaComunicaciones, origenComunicaciones: existente.origenComunicaciones }
      : { comunicaciones: local.comunicaciones, fechaComunicaciones: local.fechaComunicaciones, origenComunicaciones: local.origenComunicaciones }),
  };
}

/** Errores que se ven sin ir al servidor; dice en qué pestaña está el dato. */
export function revisarContacto(b: BloqueContacto): { mensaje: string; pestana: string } | null {
  if (b.personas.some((p) => p.nombre.trim() === "")) return { mensaje: "Persona de contacto: el nombre es obligatorio.", pestana: "personas" };
  const vacia = b.direcciones.find((d) => d.calle.trim() === "" && d.poblacion.trim() === "" && d.codigoPostal.trim() === "");
  if (vacia) return { mensaje: `Dirección${vacia.nombre.trim() ? ` «${vacia.nombre.trim()}»` : ""}: falta la calle o la población.`, pestana: "direcciones" };
  return null;
}

const compacto = (v: string) => v.replace(/\s/g, "").toLowerCase();

/**
 * Persona o dirección a la que se refiere un error (del servidor o de revisarContacto), para abrir su
 * editor: por su nombre entre comillas («Ana Pérez») o, si no tiene nombre, por el dato citado.
 */
export function elementoDelError(b: BloqueContacto, mensaje: string): { tipo: "persona" | "direccion"; clave: string } | null {
  const m = mensaje.trim();
  const citas = [...m.matchAll(/«([^»]*)»/g)].map((c) => c[1].trim());
  if (m.startsWith("Persona de contacto")) {
    const p = m.startsWith("Persona de contacto «")
      ? b.personas.find((x) => x.nombre.trim() === citas[0])
      : b.personas.find((x) => x.nombre.trim() === "");
    return p ? { tipo: "persona", clave: p.clave } : null;
  }
  if (m.startsWith("Dirección")) {
    let d: FilaDireccion | undefined;
    if (m.startsWith("Dirección «")) d = b.direcciones.find((x) => x.nombre.trim() === citas[0]);
    else {
      const sinNombre = b.direcciones.filter((x) => x.nombre.trim() === "");
      d =
        sinNombre.find((x) => citas.some((c) => c !== "" && [x.codigoPostal, x.telefono].some((v) => v.trim() !== "" && compacto(v) === compacto(c)))) ??
        sinNombre.find((x) => x.calle.trim() === "" && x.poblacion.trim() === "" && x.codigoPostal.trim() === "") ??
        sinNombre[0];
    }
    return d ? { tipo: "direccion", clave: d.clave } : null;
  }
  return null;
}

/**
 * Estado del bloque de contacto de la ficha abierta: lo carga del sujeto (el de la ficha o, en un alta,
 * el que ya tiene ese NIF) y lo guarda después de guardar la ficha. <paramref name="apertura"/> cambia
 * cada vez que se abre una ficha, para recargar aunque sea la misma.
 */
export function useContactoSujeto(sujetoId: string | null | undefined, apertura: number) {
  const [bloque, setBloque] = useState<BloqueContacto>(bloqueVacio);
  const [fichas, setFichas] = useState<RolSujeto[]>([]);
  const [error, setError] = useState<string | null>(null);
  // Persona y dirección cuyo editor está abierto: aquí y no en cada pestaña, para que sigan abiertas
  // al cambiar de pestaña y para abrir la que tiene un error.
  const [personaAbierta, abrirPersona] = useState<string | null>(null);
  const [direccionAbierta, abrirDireccion] = useState<string | null>(null);
  const tocado = useRef(false);
  const origen = useRef<string | null>(null);
  const actual = useRef(bloque);
  actual.current = bloque;

  useEffect(() => {
    tocado.current = false;
    setBloque(bloqueVacio());
    abrirPersona(null);
    abrirDireccion(null);
  }, [apertura]);

  const abrirDelError = useCallback((mensaje: string) => {
    const elemento = elementoDelError(actual.current, mensaje);
    if (elemento?.tipo === "persona") abrirPersona(elemento.clave);
    if (elemento?.tipo === "direccion") abrirDireccion(elemento.clave);
  }, []);

  /** Errores que se ven sin ir al servidor; abre el editor del elemento que falla. */
  const revisar = useCallback(() => {
    const fallo = revisarContacto(actual.current);
    if (fallo) abrirDelError(fallo.mensaje);
    return fallo;
  }, [abrirDelError]);

  useEffect(() => {
    let vigente = true;
    setError(null);
    if (!sujetoId) {
      origen.current = null;
      setFichas([]);
      if (!tocado.current) setBloque(bloqueVacio());
      return;
    }
    api
      .get<Contactabilidad>(`/sujetos/${sujetoId}/contactabilidad`)
      .then((c) => {
        if (!vigente || !c) return;
        const cargado = bloqueDesde(c);
        origen.current = sujetoId;
        setFichas(c.fichas ?? []);
        setBloque((b) => (tocado.current ? fusionar(cargado, b) : cargado));
      })
      .catch(() => {
        if (vigente) setError("No se ha podido cargar el contacto de este tercero.");
      });
    return () => {
      vigente = false;
    };
  }, [sujetoId, apertura]);

  const cambiar = useCallback((f: (b: BloqueContacto) => BloqueContacto) => {
    tocado.current = true;
    setBloque(f);
  }, []);

  /** Guarda el bloque en el sujeto en el que ha quedado la ficha (si se ha tocado algo). */
  const guardar = useCallback(async (destino: string | null | undefined) => {
    if (!tocado.current || !destino) return;
    let enviar = actual.current;
    if (destino !== origen.current) {
      const existente = await api.get<Contactabilidad>(`/sujetos/${destino}/contactabilidad`);
      enviar = fusionar(existente ? bloqueDesde(existente) : bloqueVacio(), enviar);
    }
    let guardado: Contactabilidad | undefined;
    try {
      guardado = await api.put<Contactabilidad>(`/sujetos/${destino}/contactabilidad`, cuerpoContacto(enviar));
    } catch (e) {
      if (e instanceof Error) abrirDelError(e.message);
      throw e;
    }
    tocado.current = false;
    origen.current = destino;
    if (guardado) {
      setBloque(bloqueDesde(guardado));
      setFichas(guardado.fichas ?? []);
      abrirPersona(null);
      abrirDireccion(null);
    }
  }, [abrirDelError]);

  return { bloque, cambiar, fichas, error, guardar, revisar, personaAbierta, abrirPersona, direccionAbierta, abrirDireccion };
}

export type ContactoFicha = ReturnType<typeof useContactoSujeto>;

const ETIQUETA_ROL: Record<string, string> = { cliente: "cliente", proveedor: "proveedor", acreedor: "acreedor", agricultor: "agricultor" };

/** Aviso de que el contacto es común a otras fichas del mismo NIF (solo si las hay). */
export function AvisoCompartido({ fichas, idFicha }: { fichas: RolSujeto[]; idFicha?: string }) {
  const otras = fichas.filter((f) => f.id !== idFicha);
  if (otras.length === 0) return null;
  const lista = otras.map((f) => `${ETIQUETA_ROL[f.rol] ?? f.rol} ${f.codigo ?? ""}`.trim() + (f.nombreComercial ? ` (${f.nombreComercial})` : "")).join(", ");
  return (
    <p className="aviso" role="note">
      Común a todas las fichas de este NIF ({lista}): lo que cambies aquí lo verán también ellas.
    </p>
  );
}

interface PestanaProps {
  contacto: ContactoFicha;
  prefijo: string;
  idFicha?: string;
}

/** Teléfonos y web del tercero y sus emails por documento; arriba, el email propio de la ficha. */
export function PestanaContacto({ contacto, prefijo, idFicha, emailFicha, etiquetaEmailFicha, emailObligatorio, onEmailFicha, sinEmails }: PestanaProps & {
  emailFicha: string;
  etiquetaEmailFicha: string;
  /** La empresa exige el email de la ficha. */
  emailObligatorio?: boolean;
  onEmailFicha: (v: string) => void;
  /** Qué pasa si no hay emails por documento (a dónde se envía todo). */
  sinEmails: string;
}) {
  const { bloque, cambiar } = contacto;
  const medio = (campo: "telefono" | "movil" | "fax" | "web", v: string) => cambiar((b) => ({ ...b, [campo]: v }));
  const email = (clave: string, cambio: Partial<FilaEmail>) => cambiar((b) => ({ ...b, emails: b.emails.map((e) => (e.clave === clave ? { ...e, ...cambio } : e)) }));
  // Al cambiar la decisión, la fecha pasa a hoy; sin indicar no lleva fecha ni origen.
  const decidir = (valor: Comunicaciones) =>
    cambiar((b) =>
      valor === b.comunicaciones
        ? b
        : valor === "SinIndicar"
          ? { ...b, comunicaciones: valor, fechaComunicaciones: "", origenComunicaciones: "" }
          : { ...b, comunicaciones: valor, fechaComunicaciones: hoyIso() },
    );
  const sinIndicar = bloque.comunicaciones === "SinIndicar";
  return (
    <>
      {contacto.error && <p className="aviso error" role="alert">{contacto.error}</p>}
      <div className="rejilla">
        <Campo etiqueta="Teléfono" id={`${prefijo}_tel`}>
          <input id={`${prefijo}_tel`} type="tel" value={bloque.telefono} onChange={(e) => medio("telefono", e.target.value)} />
        </Campo>
        <Campo etiqueta="Móvil" id={`${prefijo}_movil`}>
          <input id={`${prefijo}_movil`} type="tel" value={bloque.movil} onChange={(e) => medio("movil", e.target.value)} />
        </Campo>
        <Campo etiqueta="Fax" id={`${prefijo}_fax`}>
          <input id={`${prefijo}_fax`} type="tel" value={bloque.fax} onChange={(e) => medio("fax", e.target.value)} />
        </Campo>
        <Campo etiqueta="Web" id={`${prefijo}_web`} ancho={3}>
          <input id={`${prefijo}_web`} value={bloque.web} onChange={(e) => medio("web", e.target.value)} />
        </Campo>
        <Campo etiqueta={etiquetaEmailFicha} id={`${prefijo}_email`} ancho={3} obligatorio={emailObligatorio}>
          <input id={`${prefijo}_email`} type="email" value={emailFicha} onChange={(e) => onEmailFicha(e.target.value)} />
        </Campo>
      </div>

      <h3 className="seccion-ficha">Emails por documento</h3>
      {bloque.emails.length > 0 && (
        <table className="tabla-ficha">
          <thead>
            <tr>
              <th>Email</th>
              <th>Se le envía</th>
              <th>A quién</th>
              <th><span className="oculto">Acciones</span></th>
            </tr>
          </thead>
          <tbody>
            {bloque.emails.map((e, i) => (
              <tr key={e.clave}>
                <td><input aria-label={`Email ${i + 1}`} type="email" value={e.email} onChange={(ev) => email(e.clave, { email: ev.target.value })} /></td>
                <td>
                  <select aria-label={`Documentos del email ${i + 1}`} value={e.uso} onChange={(ev) => email(e.clave, { uso: ev.target.value as UsoCorreo })}>
                    {USOS_CORREO.map((u) => <option key={u.valor} value={u.valor}>{u.nombre}</option>)}
                  </select>
                </td>
                <td><input aria-label={`A quién corresponde el email ${i + 1}`} value={e.descripcion} onChange={(ev) => email(e.clave, { descripcion: ev.target.value })} /></td>
                <td className="acciones-fila">
                  <button type="button" className="btn small ghost" aria-label={`Quitar email ${i + 1}`}
                    onClick={() => cambiar((b) => ({ ...b, emails: b.emails.filter((x) => x.clave !== e.clave) }))}>✕</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
      <div className="pie-lista">
        <button type="button" className="btn small secondary"
          onClick={() => cambiar((b) => ({ ...b, emails: [...b.emails, { clave: nuevaClave(), email: "", uso: b.emails.length === 0 ? "Facturas" : "General", descripcion: "" }] }))}>
          + Añadir email
        </button>
        {bloque.emails.length === 0 && <span>{sinEmails}</span>}
      </div>

      <h3 className="seccion-ficha" id={`${prefijo}_com_titulo`}>Comunicaciones comerciales</h3>
      <div className="rejilla">
        <div className="campo">
          <label id={`${prefijo}_com`}>Publicidad por email</label>
          <div className="segmentado" role="group" aria-labelledby={`${prefijo}_com`}>
            {COMUNICACIONES.map((o) => (
              <button key={o.valor} type="button" className={bloque.comunicaciones === o.valor ? "activo" : ""}
                aria-pressed={bloque.comunicaciones === o.valor} onClick={() => decidir(o.valor)}>
                {o.nombre}
              </button>
            ))}
          </div>
        </div>
        <Campo etiqueta="Desde" id={`${prefijo}_com_fecha`}>
          <input id={`${prefijo}_com_fecha`} type="date" max={hoyIso()} disabled={sinIndicar} value={bloque.fechaComunicaciones}
            onChange={(e) => cambiar((b) => ({ ...b, fechaComunicaciones: e.target.value }))} />
        </Campo>
        <Campo etiqueta="Cómo consta" id={`${prefijo}_com_origen`}>
          <input id={`${prefijo}_com_origen`} maxLength={200} disabled={sinIndicar} value={bloque.origenComunicaciones}
            onChange={(e) => cambiar((b) => ({ ...b, origenComunicaciones: e.target.value }))} />
        </Campo>
      </div>
      <AvisoCompartido fichas={contacto.fichas} idFicha={idFicha} />
    </>
  );
}

/** Personas de contacto: lista y, debajo, la que se está editando. */
export function PestanaPersonas({ contacto, prefijo, idFicha }: PestanaProps) {
  const { bloque, cambiar, personaAbierta: abierta, abrirPersona: setAbierta } = contacto;
  const persona = bloque.personas.find((p) => p.clave === abierta);
  const editar = (cambio: Partial<FilaPersona>) =>
    cambiar((b) => ({
      ...b,
      personas: b.personas.map((p) => {
        if (p.clave === abierta) return { ...p, ...cambio };
        return cambio.principal ? { ...p, principal: false } : p;
      }),
    }));
  const anadir = () => {
    const clave = nuevaClave();
    cambiar((b) => ({
      ...b,
      personas: [...b.personas, { clave, nombre: "", cargo: "", departamento: "", telefono: "", movil: "", email: "", notas: "", principal: b.personas.length === 0 }],
    }));
    setAbierta(clave);
  };
  const quitar = (clave: string) => {
    cambiar((b) => ({ ...b, personas: b.personas.filter((p) => p.clave !== clave) }));
    if (abierta === clave) setAbierta(null);
  };

  return (
    <>
      {bloque.personas.length > 0 ? (
        <table className="tabla-ficha">
          <thead>
            <tr><th>Nombre</th><th>Cargo</th><th>Teléfono</th><th>Email</th><th><span className="oculto">Acciones</span></th></tr>
          </thead>
          <tbody>
            {bloque.personas.map((p) => (
              <tr key={p.clave} aria-selected={p.clave === abierta} className={p.clave === abierta ? "fila-activa" : undefined}>
                <td>
                  <strong>{p.nombre || "Sin nombre"}</strong>
                  {p.principal && <span className="pill ok">Principal</span>}
                </td>
                <td>{[p.cargo, p.departamento].filter(Boolean).join(" · ") || "—"}</td>
                <td>{[p.telefono, p.movil].filter(Boolean).join(" · ") || "—"}</td>
                <td>{p.email || "—"}</td>
                <td className="acciones-fila">
                  <button type="button" className="btn small secondary" onClick={() => setAbierta(p.clave === abierta ? null : p.clave)}>
                    {p.clave === abierta ? "Cerrar" : "Editar"}
                  </button>
                  <button type="button" className="btn small ghost" aria-label={`Quitar a ${p.nombre || "la persona sin nombre"}`} onClick={() => quitar(p.clave)}>✕</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <p className="vacio-ficha">Aún no hay personas de contacto.</p>
      )}

      {persona && (
        <fieldset className="editor-elemento">
          <legend>{persona.id ? `Editando a ${persona.nombre || "la persona"}` : "Nueva persona de contacto"}</legend>
          <div className="rejilla">
            <Campo etiqueta="Nombre y apellidos" id={`${prefijo}_per_nombre`}>
              <input id={`${prefijo}_per_nombre`} value={persona.nombre} autoFocus onChange={(e) => editar({ nombre: e.target.value })} />
            </Campo>
            <Campo etiqueta="Cargo" id={`${prefijo}_per_cargo`}>
              <input id={`${prefijo}_per_cargo`} value={persona.cargo} onChange={(e) => editar({ cargo: e.target.value })} />
            </Campo>
            <Campo etiqueta="Departamento" id={`${prefijo}_per_dep`}>
              <input id={`${prefijo}_per_dep`} value={persona.departamento} onChange={(e) => editar({ departamento: e.target.value })} />
            </Campo>
            <Campo etiqueta="Teléfono" id={`${prefijo}_per_tel`}>
              <input id={`${prefijo}_per_tel`} type="tel" value={persona.telefono} onChange={(e) => editar({ telefono: e.target.value })} />
            </Campo>
            <Campo etiqueta="Móvil" id={`${prefijo}_per_movil`}>
              <input id={`${prefijo}_per_movil`} type="tel" value={persona.movil} onChange={(e) => editar({ movil: e.target.value })} />
            </Campo>
            <Campo etiqueta="Email" id={`${prefijo}_per_email`}>
              <input id={`${prefijo}_per_email`} type="email" value={persona.email} onChange={(e) => editar({ email: e.target.value })} />
            </Campo>
            <Campo etiqueta="Notas" id={`${prefijo}_per_notas`} ancho={4}>
              <input id={`${prefijo}_per_notas`} value={persona.notas} onChange={(e) => editar({ notas: e.target.value })} />
            </Campo>
            <div className="campo campo-casilla">
              <label className="casilla" htmlFor={`${prefijo}_per_principal`}>
                <input id={`${prefijo}_per_principal`} type="checkbox" checked={persona.principal} onChange={(e) => editar({ principal: e.target.checked })} />
                Contacto principal
              </label>
            </div>
          </div>
        </fieldset>
      )}

      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={anadir}>+ Añadir persona</button>
      </div>
      <AvisoCompartido fichas={contacto.fichas} idFicha={idFicha} />
    </>
  );
}

/**
 * Direcciones de envío, facturación…: lista y, debajo, la que se está editando. Con `zonas` (ficha de cliente),
 * cada dirección de envío lleva su zona o ruta de reparto.
 */
export function PestanaDirecciones({ contacto, prefijo, idFicha, sinDirecciones, zonas }: PestanaProps & { sinDirecciones: string; zonas?: Opcion[] }) {
  const { bloque, cambiar, direccionAbierta: abierta, abrirDireccion: setAbierta } = contacto;
  const dir = bloque.direcciones.find((d) => d.clave === abierta);
  const editar = (cambio: Partial<FilaDireccion>) =>
    cambiar((b) => {
      const editada = b.direcciones.find((d) => d.clave === abierta);
      return {
        ...b,
        direcciones: b.direcciones.map((d) => {
          if (d.clave === abierta) {
            const nueva = { ...d, ...cambio };
            if (cambio.codigoPostal !== undefined) nueva.provincia = provinciaAlCambiarCp(cambio.codigoPostal, d.codigoPostal, d.provincia, d.pais);
            return nueva;
          }
          const uso = cambio.uso ?? editada?.uso;
          const predeterminada = cambio.predeterminada ?? editada?.predeterminada;
          return predeterminada && d.uso === uso ? { ...d, predeterminada: false } : d;
        }),
      };
    });
  const anadir = () => {
    const clave = nuevaClave();
    cambiar((b) => ({
      ...b,
      direcciones: [
        ...b.direcciones,
        {
          clave, uso: "Envio", nombre: "", calle: "", codigoPostal: "", poblacion: "", provincia: "", pais: "ES", contacto: "", telefono: "", observaciones: "",
          predeterminada: !b.direcciones.some((d) => d.uso === "Envio"), zonaRepartoId: "",
        },
      ],
    }));
    setAbierta(clave);
  };
  const quitar = (clave: string) => {
    cambiar((b) => ({ ...b, direcciones: b.direcciones.filter((d) => d.clave !== clave) }));
    if (abierta === clave) setAbierta(null);
  };
  const resumen = (d: FilaDireccion) => {
    const lugar = [d.codigoPostal, d.poblacion].filter(Boolean).join(" ") + (d.provincia && d.provincia !== d.poblacion ? ` (${d.provincia})` : "");
    return [d.calle, lugar.trim(), d.pais !== "ES" ? d.pais : ""].filter(Boolean).join(", ") || "—";
  };

  return (
    <>
      {bloque.direcciones.length > 0 ? (
        <table className="tabla-ficha">
          <thead>
            <tr>
              <th>Uso</th><th>Nombre</th><th>Dirección</th><th>Recibe</th>{zonas && <th>Ruta</th>}<th><span className="oculto">Acciones</span></th>
            </tr>
          </thead>
          <tbody>
            {bloque.direcciones.map((d) => (
              <tr key={d.clave} aria-selected={d.clave === abierta} className={d.clave === abierta ? "fila-activa" : undefined}>
                <td>
                  {nombreUsoDireccion(d.uso)}
                  {d.predeterminada && <span className="pill ok">Predeterminada</span>}
                </td>
                <td><strong>{d.nombre || "—"}</strong></td>
                <td>{resumen(d)}</td>
                <td>{[d.contacto, d.telefono].filter(Boolean).join(" · ") || "—"}</td>
                {zonas && <td>{d.uso === "Envio" && d.zonaRepartoId ? zonas.find((z) => z.id === d.zonaRepartoId)?.nombre ?? "—" : "—"}</td>}
                <td className="acciones-fila">
                  <button type="button" className="btn small secondary" onClick={() => setAbierta(d.clave === abierta ? null : d.clave)}>
                    {d.clave === abierta ? "Cerrar" : "Editar"}
                  </button>
                  <button type="button" className="btn small ghost" aria-label={`Quitar la dirección ${d.nombre || resumen(d)}`} onClick={() => quitar(d.clave)}>✕</button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      ) : (
        <p className="vacio-ficha">{sinDirecciones}</p>
      )}

      {dir && (
        <fieldset className="editor-elemento">
          <legend>{dir.id ? `Editando ${dir.nombre || "la dirección"}` : "Nueva dirección"}</legend>
          <div className="rejilla">
            <Campo etiqueta="Uso" id={`${prefijo}_dir_uso`} ancho={1}>
              <select id={`${prefijo}_dir_uso`} value={dir.uso}
                onChange={(e) => editar({ uso: e.target.value as UsoDireccion, ...(e.target.value === "Envio" ? {} : { zonaRepartoId: "" }) })}>
                {USOS_DIRECCION.map((u) => <option key={u.valor} value={u.valor}>{u.nombre}</option>)}
              </select>
            </Campo>
            <Campo etiqueta="Nombre de la dirección" id={`${prefijo}_dir_nombre`}>
              <input id={`${prefijo}_dir_nombre`} value={dir.nombre} autoFocus onChange={(e) => editar({ nombre: e.target.value })} />
            </Campo>
            <Campo etiqueta="Calle y número" id={`${prefijo}_dir_calle`} ancho={3}>
              <input id={`${prefijo}_dir_calle`} value={dir.calle} onChange={(e) => editar({ calle: e.target.value })} />
            </Campo>
            <Campo etiqueta="Código postal" id={`${prefijo}_dir_cp`} ancho={1}>
              <input id={`${prefijo}_dir_cp`} inputMode="numeric" value={dir.codigoPostal} onChange={(e) => editar({ codigoPostal: e.target.value })} />
            </Campo>
            <Campo etiqueta="Población" id={`${prefijo}_dir_pob`}>
              <input id={`${prefijo}_dir_pob`} value={dir.poblacion} onChange={(e) => editar({ poblacion: e.target.value })} />
            </Campo>
            <Campo etiqueta="Provincia" id={`${prefijo}_dir_prov`}>
              <input id={`${prefijo}_dir_prov`} value={dir.provincia} onChange={(e) => editar({ provincia: e.target.value })} />
            </Campo>
            <Campo etiqueta="País" id={`${prefijo}_dir_pais`} ancho={1}>
              <SelectorPais id={`${prefijo}_dir_pais`} valor={dir.pais} onCambio={(v) => editar({ pais: v })} />
            </Campo>
            <Campo etiqueta="Persona que recibe" id={`${prefijo}_dir_contacto`}>
              <input id={`${prefijo}_dir_contacto`} value={dir.contacto} onChange={(e) => editar({ contacto: e.target.value })} />
            </Campo>
            <Campo etiqueta="Teléfono de la dirección" id={`${prefijo}_dir_tel`}>
              <input id={`${prefijo}_dir_tel`} type="tel" value={dir.telefono} onChange={(e) => editar({ telefono: e.target.value })} />
            </Campo>
            <div className="campo campo-casilla">
              <label className="casilla" htmlFor={`${prefijo}_dir_pred`}>
                <input id={`${prefijo}_dir_pred`} type="checkbox" checked={dir.predeterminada} onChange={(e) => editar({ predeterminada: e.target.checked })} />
                Predeterminada para {nombreUsoDireccion(dir.uso).toLowerCase()}
              </label>
            </div>
            {zonas && dir.uso === "Envio" ? (
              <>
                <Campo etiqueta="Zona / ruta de reparto" id={`${prefijo}_dir_zona`}>
                  <SelectorMaestro id={`${prefijo}_dir_zona`} valor={dir.zonaRepartoId} opciones={zonas} onCambio={(v) => editar({ zonaRepartoId: v })}
                    vacioTexto="La de la ficha del cliente" />
                </Campo>
                <Campo etiqueta="Horario e instrucciones de entrega" id={`${prefijo}_dir_obs`} ancho={4}>
                  <input id={`${prefijo}_dir_obs`} value={dir.observaciones} onChange={(e) => editar({ observaciones: e.target.value })} />
                </Campo>
              </>
            ) : (
              <Campo etiqueta="Horario e instrucciones de entrega" id={`${prefijo}_dir_obs`} ancho={6}>
                <input id={`${prefijo}_dir_obs`} value={dir.observaciones} onChange={(e) => editar({ observaciones: e.target.value })} />
              </Campo>
            )}
          </div>
        </fieldset>
      )}

      <div className="pie-lista">
        <button type="button" className="btn small secondary" onClick={anadir}>+ Añadir dirección</button>
      </div>
      <AvisoCompartido fichas={contacto.fichas} idFicha={idFicha} />
    </>
  );
}
