import { useCallback, useEffect, useRef, useState, type ReactNode } from "react";
import { Enlace } from "./Enlace";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { INCOTERMS, PORTES, PORTES_COMPRA } from "../lib/comercioExterior";
import { nombreRegimen, nombreRegimenProveedor } from "../lib/regimenIva";
import type {
  ActividadTercero,
  ActividadTerceroResumen,
  ActividadTerceros,
  BloqueoTercero,
  Cliente,
  Opcion,
  Proveedor,
  RiesgoClienteResumen,
} from "../lib/tipos";
import { NOMBRES_PROCESO, vigentesDe, type RolBloqueo } from "./BloqueosTercero";
import type { Contactabilidad } from "./ContactoSujeto";
import { ESTADOS_RIESGO } from "./RiesgoCliente";
import { diasCortos } from "../lib/zonas";

// Vista rápida de clientes y proveedores (UI-1c2): al pulsar una fila de la lista, un panel al lado con lo
// que se consulta sin abrir la ficha —contacto, ventas o compras del ejercicio frente al anterior, lo
// pendiente, riesgo, condiciones y últimas facturas—, y en la lista, la columna de ventas o compras del año.

type Lado = "clientes" | "proveedores";

/** Ventas (o compras) del ejercicio de todos los terceros de un lado, para la columna de la lista. Null si no se pueden leer. */
export function useActividadTerceros(lado: Lado, recarga: unknown) {
  const [actividad, setActividad] = useState<{ ejercicio: number; porTercero: Map<string, ActividadTerceroResumen> } | null>(null);
  useEffect(() => {
    let vivo = true;
    api
      .get<ActividadTerceros>(`/${lado}/actividad`)
      .then((r) => {
        if (!vivo) return;
        setActividad(r && typeof r.ejercicio === "number" ? { ejercicio: r.ejercicio, porTercero: new Map((r.terceros ?? []).map((t) => [t.terceroId, t])) } : null);
      })
      .catch(() => vivo && setActividad(null));
    return () => {
      vivo = false;
    };
  }, [lado, recarga]);
  return actividad;
}

/** Variación en %, con signo: «+12,5 %», «−8,0 %». */
export function variacionTexto(v: number) {
  const signo = v > 0 ? "+" : v < 0 ? "−" : "";
  return `${signo}${Math.abs(v).toFixed(1).replace(".", ",")} %`;
}

/** Cifra de la columna «Ventas/Compras {año}»: la base, con la comparación con el año anterior al pasar el ratón. */
export function CifraActividad({ resumen, ejercicio }: { resumen: ActividadTerceroResumen | undefined; ejercicio: number }) {
  if (!resumen || (resumen.documentos === 0 && resumen.base === 0)) return <span title={resumen ? `Todo ${ejercicio - 1}: ${eur(resumen.baseAnterior)}` : undefined}>—</span>;
  return <span title={`Mismo periodo de ${ejercicio - 1}: ${eur(resumen.baseAnteriorMismoPeriodo)} · Todo ${ejercicio - 1}: ${eur(resumen.baseAnterior)}`}>{eur(resumen.base)}</span>;
}

/** Nombres de los maestros que cita la vista (formas de pago, comerciales…), leídos una vez al abrirla por primera vez. */
export function useNombresMaestros(rutas: readonly string[]) {
  const [nombres, setNombres] = useState<Map<string, MaestroVisto>[] | null>(null);
  const pedido = useRef(false);
  const rutasFijas = useRef(rutas);
  const pedir = useCallback(() => {
    if (pedido.current) return;
    pedido.current = true;
    void Promise.all(
      rutasFijas.current.map((r) =>
        api
          .get<MaestroVisto[]>(r)
          .then((xs) => new Map((Array.isArray(xs) ? xs : []).map((o) => [o.id, o])))
          .catch(() => new Map<string, MaestroVisto>()),
      ),
    ).then(setNombres);
  }, []);
  return { nombres, pedir };
}
export type NombresMaestros = ReturnType<typeof useNombresMaestros>;

/** Un elemento de un maestro tal como lo devuelve su lista (la zona trae además sus días y su transportista). */
type MaestroVisto = Opcion & { diasReparto?: number[]; transportista?: string | null };

/** Nombre de un maestro citado por id: «…» mientras se leen los maestros; null si no hay id. */
const nombreDe = (mapa: Map<string, MaestroVisto> | undefined, id: string | null | undefined) => (id ? mapa?.get(id)?.nombre ?? "…" : null);

/** Maestros que cita la vista de un cliente: formas de pago de cobro, comerciales, tarifas, zonas y transportistas. */
export const MAESTROS_CLIENTE = ["/formas-pago?uso=cobros", "/comerciales", "/tarifas", "/zonas-reparto", "/transportistas"] as const;
/** Maestros que cita la vista de un proveedor: formas de pago de pago y transportistas. */
export const MAESTROS_PROVEEDOR = ["/formas-pago?uso=pagos", "/transportistas"] as const;

/** Actividad y contacto del tercero que se está viendo (undefined mientras se leen; null si no se pueden leer). */
function useDatosVista(lado: Lado, terceroId: string, sujetoId: string | null | undefined) {
  const [actividad, setActividad] = useState<ActividadTercero | null | undefined>(undefined);
  const [contacto, setContacto] = useState<Contactabilidad | null | undefined>(sujetoId ? undefined : null);
  useEffect(() => {
    let vivo = true;
    api
      .get<ActividadTercero>(`/${lado}/${terceroId}/actividad`)
      .then((r) => vivo && setActividad(r && typeof r.ejercicio === "number" ? r : null))
      .catch(() => vivo && setActividad(null));
    if (sujetoId)
      api
        .get<Contactabilidad>(`/sujetos/${sujetoId}/contactabilidad`)
        .then((r) => vivo && setContacto(r ?? null))
        .catch(() => vivo && setContacto(null));
    return () => {
      vivo = false;
    };
  }, [lado, terceroId, sujetoId]);
  return { actividad, contacto };
}

function Seccion({ titulo, children }: { titulo: string; children: ReactNode }) {
  return (
    <section className="vr-seccion" aria-label={titulo}>
      <h3>{titulo}</h3>
      {children}
    </section>
  );
}

/** Pares etiqueta/valor; los que no tienen valor no salen. */
function Datos({ filas }: { filas: [string, ReactNode][] }) {
  const con = filas.filter(([, v]) => v !== null && v !== undefined && v !== "" && v !== false);
  if (con.length === 0) return null;
  return (
    <dl className="vr-datos">
      {con.map(([etiqueta, valor]) => (
        <div key={etiqueta}>
          <dt>{etiqueta}</dt>
          <dd>{valor}</dd>
        </div>
      ))}
    </dl>
  );
}

function Identidad({ codigo, nif, calle, codigoPostal, poblacion, provincia, marcas }: {
  codigo?: string | null; nif?: string | null; calle?: string; codigoPostal?: string; poblacion?: string; provincia?: string; marcas: ReactNode;
}) {
  const lugar = [codigoPostal, poblacion].filter(Boolean).join(" ") + (provincia && provincia !== poblacion ? ` (${provincia})` : "");
  return (
    <div className="vr-identidad">
      <div className="marcas">{marcas}</div>
      {(codigo || nif) && (
        <p>
          {codigo && (
            <>
              <span className="vr-nota">Código </span>
              <span className="mono">{codigo}</span>
            </>
          )}
          {codigo && nif && <span className="vr-nota"> · </span>}
          {nif && (
            <>
              <span className="vr-nota">NIF </span>
              <span className="mono">{nif}</span>
            </>
          )}
        </p>
      )}
      {(calle || lugar.trim()) && (
        <p>
          {calle}
          {calle && lugar.trim() && <br />}
          {lugar.trim()}
        </p>
      )}
    </div>
  );
}

/** Bloqueos y avisos vigentes de su lado, con el motivo: lo primero que se ve. */
function Avisos({ rol, lista }: { rol: RolBloqueo; lista: BloqueoTercero[] }) {
  const { bloqueos, avisos } = vigentesDe(rol, lista);
  if (bloqueos.length + avisos.length === 0) return null;
  return (
    <ul className="vr-avisos">
      {[...bloqueos, ...avisos].map((b) => (
        <li key={b.id} className={b.nivel === "Bloqueo" ? "err" : "warn"}>
          <strong>{b.nivel === "Bloqueo" ? "Bloqueado" : "Aviso"} · {NOMBRES_PROCESO[b.proceso].toLowerCase()}</strong>
          <span>{b.motivo}</span>
          {b.fechaFin && <span className="vr-nota">Hasta el {fecha(b.fechaFin)}</span>}
        </li>
      ))}
    </ul>
  );
}

function Contacto({ contacto, emailFicha }: { contacto: Contactabilidad | null | undefined; emailFicha?: string | null }) {
  if (contacto === undefined) return <p className="vr-nota">Leyendo el contacto…</p>;
  const principal = contacto?.contactos.find((p) => p.principal) ?? contacto?.contactos[0];
  const emails = contacto?.emails.length ? contacto.emails : emailFicha ? [{ id: "ficha", email: emailFicha, uso: "General" as const, descripcion: null }] : [];
  const tel = (n: string | null | undefined) => (n ? <a href={`tel:${n.replace(/\s+/g, "")}`}>{n}</a> : null);
  const filas: [string, ReactNode][] = [
    ["Teléfono", tel(contacto?.telefono)],
    ["Móvil", tel(contacto?.movil)],
    [
      emails.length > 1 ? "Correos" : "Correo",
      emails.length ? (
        <span className="vr-lista">
          {emails.map((e) => (
            <span key={e.id}>
              <a href={`mailto:${e.email}`}>{e.email}</a>
              {e.uso !== "General" && <span className="vr-nota"> · {e.uso === "Pagos" ? "pagos" : e.uso.toLowerCase()}</span>}
            </span>
          ))}
        </span>
      ) : null,
    ],
    ["Web", contacto?.web ? <a href={/^https?:\/\//i.test(contacto.web) ? contacto.web : `https://${contacto.web}`} target="_blank" rel="noreferrer">{contacto.web}</a> : null],
    [
      "Persona",
      principal ? (
        <span className="vr-lista">
          <span>
            {principal.nombre}
            {principal.cargo && <span className="vr-nota"> · {principal.cargo}</span>}
          </span>
          {(principal.telefono || principal.movil) && <span>{tel(principal.movil ?? principal.telefono)}</span>}
          {principal.email && <a href={`mailto:${principal.email}`}>{principal.email}</a>}
        </span>
      ) : null,
    ],
  ];
  const hay = filas.some(([, v]) => v);
  return <Seccion titulo="Contacto">{hay ? <Datos filas={filas} /> : <p className="vr-nota">Sin teléfonos ni correos.</p>}</Seccion>;
}

/** El mismo día del año anterior, como DD/MM/AAAA (el 29 de febrero pasa al 28). */
function mismoDiaAnterior(hasta: string) {
  const [anio, mes, diaMes] = hasta.slice(0, 10).split("-");
  return `${mes === "02" && diaMes === "29" ? "28" : diaMes}/${mes}/${Number(anio) - 1}`;
}

/** Ventas o compras del ejercicio frente al anterior y lo pendiente. */
function Actividad({ actividad, lado }: { actividad: ActividadTercero | null | undefined; lado: Lado }) {
  if (actividad === undefined) return <p className="vr-nota">Leyendo la actividad…</p>;
  if (actividad === null) return null;
  const venta = lado === "clientes";
  const a = actividad;
  const anterior = a.ejercicio - 1;
  const sinAnterior = a.baseAnterior === 0 && a.baseAnteriorMismoPeriodo === 0;
  return (
    <Seccion titulo={`${venta ? "Ventas" : "Compras"} ${a.ejercicio}`}>
      <div className="vr-cifra">
        <strong title="Base imponible">{eur(a.base)}</strong>
        {a.variacion !== null && (
          <span className={`vr-variacion ${a.variacion > 0 ? "sube" : a.variacion < 0 ? "baja" : ""}`} title={`Frente al mismo periodo de ${anterior}`}>
            {variacionTexto(a.variacion)}
          </span>
        )}
      </div>
      <Datos
        filas={[
          ["Con impuestos", eur(a.total)],
          [`Hasta el ${mismoDiaAnterior(a.hasta)}`, sinAnterior ? null : eur(a.baseAnteriorMismoPeriodo)],
          [`Todo ${anterior}`, sinAnterior ? (venta ? "Sin ventas" : "Sin compras") : eur(a.baseAnterior)],
          [venta ? "Facturas emitidas" : "Facturas recibidas", String(a.documentos)],
          ["Última", a.ultimoDocumento ? fecha(a.ultimoDocumento) : "Ninguna"],
          [
            venta ? "Pendiente de cobro" : "Pendiente de pago",
            <span className={a.pendiente > 0 ? "vr-pendiente" : undefined}>
              {eur(a.pendiente)}
              {a.documentosPendientes > 0 && <span className="vr-nota"> · {a.documentosPendientes} {a.documentosPendientes === 1 ? "factura" : "facturas"}</span>}
            </span>,
          ],
        ]}
      />
    </Seccion>
  );
}

/** Las últimas facturas emitidas o recibidas, con lo que queda de cada una. */
function UltimasFacturas({ actividad, lado }: { actividad: ActividadTercero | null | undefined; lado: Lado }) {
  if (!actividad || actividad.recientes.length === 0) return null;
  const venta = lado === "clientes";
  return (
    <Seccion titulo="Últimas facturas">
      <table className="vr-documentos">
        <thead>
          <tr>
            <th>Factura</th>
            <th className="num">Total</th>
            <th className="num">Pendiente</th>
          </tr>
        </thead>
        <tbody>
          {actividad.recientes.map((d) => (
            <tr key={d.id}>
              <td>
                <span className="vr-documento">
                  <span className="mono">{d.numero || d.concepto || "Sin número"}</span>
                  <span className="vr-nota">{fecha(d.fecha)}</span>
                </span>
              </td>
              <td className="num">{eur(d.total)}</td>
              <td className="num">
                {d.estado === "Anulada" || d.estado === "Anulado" ? (
                  <span className="pill err">{d.estado}</span>
                ) : d.estado === "Rectificada" ? (
                  <span className="pill">Rectificada</span>
                ) : d.estado === "PendienteAprobacion" ? (
                  <span className="pill warn">Por aprobar</span>
                ) : d.pendiente > 0 ? (
                  eur(d.pendiente)
                ) : (
                  <span className="pill ok">{venta ? "Cobrada" : "Pagada"}</span>
                )}
              </td>
            </tr>
          ))}
        </tbody>
      </table>
    </Seccion>
  );
}

const nombrePortes = (lista: typeof PORTES, valor: string | undefined) => (valor && valor !== "NoAplica" ? lista.find((p) => p.valor === valor)?.nombre ?? valor : null);
const nombreIncoterm = (codigo: string | null | undefined) => (codigo ? `${codigo} · ${INCOTERMS.find((i) => i.codigo === codigo)?.nombre ?? ""}`.replace(/ · $/, "") : null);
const porcentaje = (n: number | undefined) => (n ? `${String(n).replace(".", ",")} %` : null);

interface PropsCliente {
  cliente: Cliente;
  riesgo: RiesgoClienteResumen | undefined;
  bloqueos: BloqueoTercero[];
  maestros: NombresMaestros;
  marcas: ReactNode;
}

/** Vista rápida de un cliente. */
export function VistaRapidaCliente({ cliente: c, riesgo, bloqueos, maestros, marcas }: PropsCliente) {
  const { actividad, contacto } = useDatosVista("clientes", c.id, c.sujetoId);
  const { pedir, nombres } = maestros;
  useEffect(pedir, [pedir]);
  const [formasPago, comerciales, tarifas, zonas, transportistas] = nombres ?? [];
  const estadoRiesgo = riesgo ? ESTADOS_RIESGO[riesgo.estado] : null;
  const zona = c.zonaRepartoId ? zonas?.get(c.zonaRepartoId) : undefined;
  const dias = zona?.diasReparto?.length ? diasCortos(zona.diasReparto) : "";
  // Sin transportista habitual, los documentos llevan el de la ruta de su zona.
  const transportista = nombreDe(transportistas, c.transportistaHabitualId) ?? (zona?.transportista ? `${zona.transportista} (el de su ruta)` : null);
  return (
    <div className="vr">
      <Identidad codigo={c.codigo} nif={c.nifFiscal ?? c.nifIva} calle={c.calle} codigoPostal={c.codigoPostal} poblacion={c.poblacion} provincia={c.provincia} marcas={marcas} />
      <Avisos rol="cliente" lista={bloqueos} />
      <Contacto contacto={contacto} emailFicha={c.email} />
      <Actividad actividad={actividad} lado="clientes" />
      {riesgo && estadoRiesgo && (
        <Seccion titulo="Riesgo">
          <Datos
            filas={[
              ["Riesgo", <span className="num">{eur(riesgo.riesgo)}</span>],
              ["Límite", riesgo.limite != null ? eur(riesgo.limite) : "Sin límite"],
              ["Disponible", riesgo.disponible != null ? <span className={riesgo.disponible < 0 ? "vr-pendiente" : undefined}>{eur(riesgo.disponible)}</span> : null],
              ["Vencido", riesgo.vencido > 0 ? <span className="vr-pendiente">{eur(riesgo.vencido)}</span> : eur(0)],
              ["Estado", <span className={`pill ${estadoRiesgo.clase}`}>{estadoRiesgo.nombre}</span>],
            ]}
          />
        </Seccion>
      )}
      <Seccion titulo="Condiciones">
        <Datos
          filas={[
            ["Se factura a", c.facturarAId ? <Enlace a={`/clientes/${c.facturarAId}`}>{c.facturarANombre}</Enlace> : null],
            ["Forma de pago", nombreDe(formasPago, c.formaPagoDefectoId) ?? "La de la empresa"],
            ["Divisa", c.divisa],
            ["Comercial", nombreDe(comerciales, c.comercialId) ?? "Sin comercial"],
            ["Tarifa", nombreDe(tarifas, c.tarifaId)],
            ["Zona de reparto", c.zonaRepartoId ? `${nombreDe(zonas, c.zonaRepartoId)}${dias ? ` · ${dias}` : ""}` : null],
            ["Transportista", transportista],
            ["Pronto pago", porcentaje(c.descuentoProntoPago)],
            ["Portes", nombrePortes(PORTES, c.portes)],
            ["Incoterm", nombreIncoterm(c.incoterm)],
            ["IVA", c.regimenIva && c.regimenIva !== "General" ? nombreRegimen(c.regimenIva) : null],
            ["Recargo eq.", c.recargoEquivalencia ? "Sí" : null],
          ]}
        />
      </Seccion>
      <UltimasFacturas actividad={actividad} lado="clientes" />
    </div>
  );
}

interface PropsProveedor {
  proveedor: Proveedor;
  bloqueos: BloqueoTercero[];
  maestros: NombresMaestros;
  marcas: ReactNode;
}

/** Vista rápida de un proveedor o acreedor. */
export function VistaRapidaProveedor({ proveedor: p, bloqueos, maestros, marcas }: PropsProveedor) {
  const { actividad, contacto } = useDatosVista("proveedores", p.id, p.sujetoId);
  const { pedir, nombres } = maestros;
  useEffect(pedir, [pedir]);
  const [formasPago, transportistas] = nombres ?? [];
  return (
    <div className="vr">
      <Identidad codigo={p.codigo} nif={p.nifFiscal ?? p.nifIva} calle={p.calle} codigoPostal={p.codigoPostal} poblacion={p.poblacion} provincia={p.provincia} marcas={marcas} />
      <Avisos rol="proveedor" lista={bloqueos} />
      <Contacto contacto={contacto} emailFicha={p.email} />
      <Actividad actividad={actividad} lado="proveedores" />
      <Seccion titulo="Condiciones de compra">
        <Datos
          filas={[
            ["Forma de pago", nombreDe(formasPago, p.formaPagoDefectoId) ?? "La de la empresa"],
            ["Pronto pago", porcentaje(p.descuentoProntoPago)],
            ["Portes", nombrePortes(PORTES_COMPRA, p.portes)],
            ["Incoterm", nombreIncoterm(p.incoterm)],
            ["Transportista", nombreDe(transportistas, p.transportistaHabitualId)],
            ["Plazo de entrega", p.plazoEntregaDias != null ? `${p.plazoEntregaDias} ${p.plazoEntregaDias === 1 ? "día" : "días"}` : null],
            ["Pedido mínimo", p.pedidoMinimo != null ? eur(p.pedidoMinimo) : null],
          ]}
        />
      </Seccion>
      <Seccion titulo="Fiscal">
        <Datos
          filas={[
            ["Régimen de IVA", nombreRegimenProveedor(p.regimenIva)],
            ["IVA por defecto", p.codigoIvaDefecto ?? (!p.regimenIva || p.regimenIva === "General" ? "El general de la empresa" : "El de su régimen")],
            ["Retención", p.porcentajeIrpfDefecto ? `${String(p.porcentajeIrpfDefecto).replace(".", ",")} % · ${p.claveRetencion ?? "G01"}` : "Sin retención"],
            ["Criterio de caja", p.criterioCaja ? "Sí" : null],
          ]}
        />
      </Seccion>
      <UltimasFacturas actividad={actividad} lado="proveedores" />
    </div>
  );
}
