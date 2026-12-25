import { Enlace } from "./Enlace";
import { Cifra } from "./Cifra";
import { useEffect, useState, type ReactNode } from "react";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import {
  contar,
  descargarSituacion,
  nombreArchivoSituacion,
  nombreEstadoPedidoVenta,
  textoBloqueo,
  variacion,
  type BloqueoSituacion,
  type LadoSituacion,
  type SituacionCliente,
  type SituacionProveedor,
} from "../lib/situacion";
import { situacionDeCompra } from "../lib/pedidosCompra";
import type { ActividadTercero, EstadoRiesgo } from "../lib/tipos";
import { ESTADOS_RIESGO } from "./RiesgoCliente";

// Pestaña «Situación» de la ficha de cliente y de proveedor (T7e2a): lo abierto con el tercero en la empresa
// activa de un vistazo —riesgo o pendiente de pago frente al límite, vencido, pedidos, albaranes sin facturar,
// presupuestos, actividad del ejercicio y bloqueos— y su impreso en PDF.

/** Lee la situación del tercero al abrir la pestaña. */
function useSituacion<T>(lado: LadoSituacion, id: string) {
  const [datos, setDatos] = useState<T | null>(null);
  const [error, setError] = useState<string | null>(null);
  useEffect(() => {
    let vivo = true;
    setDatos(null);
    setError(null);
    api
      .get<T>(`/${lado}/${id}/situacion`)
      .then((r) => vivo && setDatos(r))
      .catch((e: unknown) => vivo && setError(e instanceof Error ? e.message : "No se pudo leer la situación."));
    return () => {
      vivo = false;
    };
  }, [lado, id]);
  return { datos, error };
}

const tonoEstado = (e: EstadoRiesgo) => (e === "Superado" ? "neg" : e === "CercaDelLimite" ? "warn" : e === "Holgado" ? "pos" : undefined);

/** Barra superior: fecha de la situación y botón de imprimir. */
function BarraSituacion({ lado, id, archivo, aLaFecha }: { lado: LadoSituacion; id: string; archivo: string; aLaFecha: string }) {
  const [imprimiendo, setImprimiendo] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const imprimir = async () => {
    setImprimiendo(true);
    setError(null);
    try {
      await descargarSituacion(lado, id, archivo);
    } catch (e) {
      setError(e instanceof Error ? e.message : "No se pudo generar el PDF.");
    } finally {
      setImprimiendo(false);
    }
  };
  return (
    <>
      <div className="barra-situacion">
        <span>Situación a {fecha(aLaFecha)} en la empresa activa</span>
        <button type="button" className="btn small secondary" onClick={() => void imprimir()} disabled={imprimiendo}>
          {imprimiendo ? "Generando…" : "Imprimir situación"}
        </button>
      </div>
      {error && <p className="aviso error" role="alert">{error}</p>}
    </>
  );
}

function Avisos({ activo, rol, superado, bloqueos }: { activo: boolean; rol: string; superado: string | null; bloqueos: BloqueoSituacion[] }) {
  if (activo && !superado && bloqueos.length === 0) return null;
  return (
    <div className="avisos-situacion">
      {!activo && <p className="aviso">{rol} dado de baja: no disponible en documentos nuevos.</p>}
      {superado && <p className="aviso error">{superado}</p>}
      {bloqueos.map((b, i) => (
        <p key={i} className={b.nivel === "Bloqueo" ? "aviso error" : "aviso"}>{textoBloqueo(b, fecha)}</p>
      ))}
    </div>
  );
}

/** Una sección con su tabla, o la frase de que no hay nada. */
function Seccion({ titulo, vacia, sinDatos, nota, ancha, children }: { titulo: string; vacia: boolean; sinDatos: string; nota?: string; ancha?: boolean; children: ReactNode }) {
  return (
    <section className={ancha ? "seccion-situacion ancha" : "seccion-situacion"} aria-label={titulo}>
      <h3 className="seccion-ficha">{titulo}</h3>
      {vacia ? <p className="vacio-ficha">{sinDatos}</p> : <div className="tabla-acotada">{children}</div>}
      {!vacia && nota && <p className="nota-campo">{nota}</p>}
    </section>
  );
}

function CifraActividad({ que, a }: { que: string; a: ActividadTercero | null }) {
  if (!a) return <Cifra titulo={que} valor="—" />;
  const detalle = a.variacion != null
    ? `${variacion(a.variacion)} frente a ${a.ejercicio - 1}`
    : `${a.ejercicio - 1} a la misma fecha: ${eur(a.baseAnteriorMismoPeriodo)}`;
  return <Cifra titulo={`${que} ${a.ejercicio}`} valor={eur(a.base)} detalle={detalle} />;
}

function UltimasFacturas({ a, titulo, base }: { a: ActividadTercero | null; titulo: string; /** Dónde se abre cada una. */ base?: string }) {
  const recientes = a?.recientes ?? [];
  return (
    <Seccion titulo={titulo} vacia={recientes.length === 0} sinDatos="Sin facturas." ancha>
      <table className="tabla-ficha">
        <thead>
          <tr><th>Factura</th><th>Fecha</th><th>Concepto</th><th>Estado</th><th className="num">Total</th><th className="num">Pendiente</th></tr>
        </thead>
        <tbody>
          {recientes.map((d) => (
            <tr key={d.id}>
              <td className="mono">{base ? <Enlace a={`${base}/${d.id}`}>{d.numero}</Enlace> : d.numero || "—"}</td>
              <td>{fecha(d.fecha)}</td>
              <td className="texto">{d.concepto ?? "—"}</td>
              <td>{d.estado}</td>
              <td className="num">{eur(d.total)}</td>
              <td className="num">{d.pendiente !== 0 ? eur(d.pendiente) : "—"}</td>
            </tr>
          ))}
        </tbody>
      </table>
    </Seccion>
  );
}

/** Pestaña «Situación» del cliente. */
export function PestanaSituacionCliente({ clienteId }: { clienteId: string }) {
  const { datos: s, error } = useSituacion<SituacionCliente>("clientes", clienteId);
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!s) return <p className="vacio-ficha">Calculando la situación…</p>;

  const r = s.riesgo;
  const estado = ESTADOS_RIESGO[r.estado];
  const vencidas = r.facturas.filter((f) => f.vencido > 0).length;
  const vigentes = s.presupuestos.filter((p) => !p.caducado).length;
  const superado = r.estado === "Superado" && r.limite != null ? `Riesgo superado: ${eur(r.riesgo)} sobre un límite de ${eur(r.limite)}.` : null;

  return (
    <>
      <BarraSituacion lado="clientes" id={clienteId} archivo={nombreArchivoSituacion("cliente", s.cliente, s.aLaFecha)} aLaFecha={s.aLaFecha} />
      <Avisos activo={s.cliente.activo} rol="Cliente" superado={superado} bloqueos={s.bloqueos} />

      <div className="cifras-riesgo" aria-label="Cifras de la situación">
        <Cifra titulo="Riesgo" valor={eur(r.riesgo)} tono={tonoEstado(r.estado)}
          detalle={r.limite != null ? `${String(r.porcentajeConsumido ?? 0).replace(".", ",")} % de ${eur(r.limite)} · ${estado.nombre}` : null} />
        <Cifra titulo="Disponible" valor={r.disponible == null ? "Sin límite" : eur(r.disponible)} tono={r.disponible != null && r.disponible < 0 ? "neg" : undefined}
          detalle={r.avalVigente > 0 ? `avales ${eur(r.avalVigente)}` : null} />
        <Cifra titulo="Vencido" valor={eur(r.vencido)} tono={r.vencido > 0 ? "neg" : undefined}
          detalle={vencidas === 0 ? "sin importe vencido" : contar(vencidas, "factura vencida", "facturas vencidas")} />
        <Cifra titulo="Por vencer" valor={eur(r.porVencer)} detalle={r.abonosPendientes !== 0 ? `abonos ${eur(r.abonosPendientes)}` : null} />
        <Cifra titulo="Servido sin facturar" valor={eur(r.servidoSinFacturar)} detalle={r.incluyeServidoSinFacturar ? "suma al riesgo" : "no computa en el riesgo"} />
        <Cifra titulo="Pedido sin servir" valor={eur(r.pedidoSinServir)} detalle={r.incluyePedidosSinServir ? "suma al riesgo" : "no computa en el riesgo"} />
        <CifraActividad que="Ventas" a={s.actividad} />
        <Cifra titulo="Presupuestos vigentes" valor={eur(s.totalPresupuestos)}
          detalle={contar(vigentes, "abierto", "abiertos") + (s.presupuestos.length > vigentes ? ` · ${contar(s.presupuestos.length - vigentes, "caducado", "caducados")}` : "")} />
      </div>

      <div className="secciones-situacion">
        <Seccion titulo="Facturas pendientes de cobro" vacia={r.facturas.length === 0} sinDatos="Sin facturas pendientes de cobro." ancha>
          <table className="tabla-ficha">
            <thead>
              <tr><th>Factura</th><th>Emisión</th><th>Vence</th><th className="num">Pendiente</th><th className="num">Vencido</th></tr>
            </thead>
            <tbody>
              {r.facturas.map((f) => (
                <tr key={f.id}>
                  <td><Enlace a={`/facturas/${f.id}`} className="mono">{f.numero}</Enlace>{f.pendiente < 0 && <span className="pill">Abono</span>}</td>
                  <td>{fecha(f.fechaEmision)}</td>
                  <td>{f.proximoVencimiento ? fecha(f.proximoVencimiento) : "—"}{f.vencido > 0 && <> <span className="pill err">{f.diasVencido} d</span></>}</td>
                  <td className="num">{eur(f.pendiente)}</td>
                  <td className="num">{f.vencido > 0 ? <span className="neg">{eur(f.vencido)}</span> : "—"}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Seccion>

        <Seccion titulo="Pedidos abiertos" vacia={r.pedidos.length === 0} sinDatos="Sin pedidos abiertos." nota="Con IVA, importe pendiente de facturar de cada pedido.">
          <table className="tabla-ficha">
            <thead>
              <tr><th>Pedido</th><th>Fecha</th><th>Estado</th><th className="num">Servido sin facturar</th><th className="num">Sin servir</th></tr>
            </thead>
            <tbody>
              {r.pedidos.map((p) => (
                <tr key={p.pedidoId ?? p.albaranId}>
                  <td><Enlace a={p.pedidoId ? `/pedidos-venta/${p.pedidoId}` : `/albaranes/${p.albaranId}`} className="mono">{p.numeroCompleto}</Enlace>{p.entregadoA && <span className="dato-menor">{p.entregadoA}</span>}</td>
                  <td>{fecha(p.fecha)}</td>
                  <td>{p.pedidoId ? nombreEstadoPedidoVenta(p.estado) : "Albarán sin pedido"}</td>
                  <td className="num">{eur(p.servidoSinFacturar)}</td>
                  <td className="num">{eur(p.sinServir)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Seccion>

        <Seccion titulo="Presupuestos abiertos" vacia={s.presupuestos.length === 0} sinDatos="Sin presupuestos abiertos.">
          <table className="tabla-ficha">
            <thead>
              <tr><th>Presupuesto</th><th>Fecha</th><th>Validez</th><th className="num">Total</th></tr>
            </thead>
            <tbody>
              {s.presupuestos.map((p) => (
                <tr key={p.id}>
                  <td className="mono">{p.numeroCompleto}</td>
                  <td>{fecha(p.fecha)}</td>
                  <td>{fecha(p.validez)}{p.caducado && <> <span className="pill warn">Caducado</span></>}</td>
                  <td className="num">{eur(p.total)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Seccion>

        <Seccion titulo="Albaranes pendientes de facturar" vacia={s.albaranes.length === 0} sinDatos="Sin albaranes pendientes de facturar." ancha
          nota="Según el precio del albarán.">
          <table className="tabla-ficha">
            <thead>
              <tr><th>Albarán</th><th>Fecha</th><th>Pedido</th><th>Referencia</th><th className="num">Base</th><th className="num">Con IVA</th></tr>
            </thead>
            <tbody>
              {s.albaranes.map((a) => (
                <tr key={a.albaranId}>
                  <td><Enlace a={`/albaranes/${a.albaranId}`} className="mono">{a.numeroCompleto}</Enlace>{a.estado === "PendienteValorar" && <span className="pill warn">Sin precio</span>}{a.entregadoA && <span className="dato-menor">{a.entregadoA}</span>}</td>
                  <td>{fecha(a.fecha)}</td>
                  <td className="mono">{a.pedidoId ? <Enlace a={`/pedidos-venta/${a.pedidoId}`}>{a.pedidoNumero}</Enlace> : a.pedidoNumero ?? "—"}</td>
                  <td className="texto">{a.referencia ?? "—"}</td>
                  <td className="num">{eur(a.base)}</td>
                  <td className="num">{eur(a.importe)}</td>
                </tr>
              ))}
              <tr className="fila-total"><td colSpan={4}>Total</td><td className="num">{eur(s.albaranes.reduce((t, a) => t + a.base, 0))}</td><td className="num">{eur(s.totalAlbaranes)}</td></tr>
            </tbody>
          </table>
        </Seccion>

        <UltimasFacturas a={s.actividad} titulo="Últimas facturas emitidas" base="/facturas" />
      </div>
    </>
  );
}

/** Pestaña «Situación» del proveedor o acreedor. */
export function PestanaSituacionProveedor({ proveedorId }: { proveedorId: string }) {
  const { datos: s, error } = useSituacion<SituacionProveedor>("proveedores", proveedorId);
  if (error) return <p className="aviso error" role="alert">{error}</p>;
  if (!s) return <p className="vacio-ficha">Calculando la situación…</p>;

  const c = s.compras;
  const estado = ESTADOS_RIESGO[s.estado];
  const vencidos = s.vencimientos.filter((v) => v.diasVencido > 0).length;
  const superado = s.estado === "Superado" && s.limite != null
    ? `Límite superado: ${eur(s.pendientePago)} pendientes de pago sobre un límite de ${eur(s.limite)}.`
    : null;

  return (
    <>
      <BarraSituacion lado="proveedores" id={proveedorId} archivo={nombreArchivoSituacion(s.esAcreedor ? "acreedor" : "proveedor", s.proveedor, s.aLaFecha)}
        aLaFecha={s.aLaFecha} />
      <Avisos activo={s.proveedor.activo} rol={s.esAcreedor ? "Acreedor" : "Proveedor"} superado={superado} bloqueos={s.bloqueos} />

      <div className="cifras-riesgo" aria-label="Cifras de la situación">
        <Cifra titulo="Pendiente de pago" valor={eur(s.pendientePago)} tono={tonoEstado(s.estado)}
          detalle={s.limite != null ? `${String(s.porcentajeConsumido ?? 0).replace(".", ",")} % de ${eur(s.limite)} · ${estado.nombre}` : contar(s.vencimientos.length, "plazo", "plazos")} />
        <Cifra titulo="Disponible" valor={s.disponible == null ? "Sin límite" : eur(s.disponible)} tono={s.disponible != null && s.disponible < 0 ? "neg" : undefined} />
        <Cifra titulo="Vencido" valor={eur(s.vencido)} tono={s.vencido > 0 ? "neg" : undefined}
          detalle={vencidos === 0 ? "sin importe vencido" : contar(vencidos, "plazo vencido", "plazos vencidos")} />
        <Cifra titulo="Por vencer" valor={eur(s.porVencer)} detalle={contar(s.vencimientos.length - vencidos, "plazo", "plazos")} />
        <Cifra titulo="Recibido sin facturar" valor={eur(c.recibidoSinFacturar)} detalle={contar(c.albaranes.length, "albarán", "albaranes")} />
        <Cifra titulo="Pendiente de recibir" valor={eur(c.pendienteRecibir)} detalle={contar(c.pedidos.length, "pedido abierto", "pedidos abiertos")} />
        <Cifra titulo="Pendiente de facturar" valor={eur(c.pendienteFacturar)} detalle="sin IVA" />
        <CifraActividad que="Compras" a={s.actividad} />
      </div>

      <div className="secciones-situacion">
        <Seccion titulo="Vencimientos pendientes de pago" vacia={s.vencimientos.length === 0} sinDatos="Sin vencimientos pendientes de pago." ancha>
          <table className="tabla-ficha">
            <thead>
              <tr><th>Factura</th><th>Plazo</th><th>Vence</th><th className="num">Importe</th><th className="num">Pendiente</th></tr>
            </thead>
            <tbody>
              {s.vencimientos.map((v) => (
                <tr key={`${v.gastoId}-${v.numero}`}>
                  <td className="texto">{v.numeroFacturaProveedor ? <span className="mono">{v.numeroFacturaProveedor}</span> : v.concepto}</td>
                  <td>{v.totalPlazos > 1 ? `${v.numero}/${v.totalPlazos}` : "Único"}</td>
                  <td>{fecha(v.fecha)}{v.diasVencido > 0 && <> <span className="pill err">{v.diasVencido} d</span></>}</td>
                  <td className="num">{eur(v.importe)}</td>
                  <td className="num">{eur(v.pendiente)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Seccion>

        <Seccion titulo="Pedidos de compra abiertos" vacia={c.pedidos.length === 0} sinDatos="Sin pedidos de compra abiertos." nota="Sin IVA.">
          <table className="tabla-ficha">
            <thead>
              <tr><th>Pedido</th><th>Fecha</th><th>Estado</th><th className="num">Recibido sin facturar</th><th className="num">Pendiente de recibir</th><th className="num">Pendiente de facturar</th></tr>
            </thead>
            <tbody>
              {c.pedidos.map((p) => (
                <tr key={p.pedidoId}>
                  <td><Enlace a={`/pedidos-compra/${p.pedidoId}`} className="mono">{p.numeroCompleto}</Enlace></td>
                  <td>{fecha(p.fecha)}</td>
                  <td>{situacionDeCompra({ situacion: p.estado === "Recibido" && p.pendienteRecibir > 0 ? "RecibidoParcial" : p.estado }).nombre}</td>
                  <td className="num">{eur(p.recibidoSinFacturar)}</td>
                  <td className="num">{eur(p.pendienteRecibir)}</td>
                  <td className="num">{eur(p.pendienteFacturar)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Seccion>

        <Seccion titulo="Albaranes pendientes de facturar" vacia={c.albaranes.length === 0} sinDatos="Sin albaranes pendientes de facturar."
          nota="Sin IVA. El importe pendiente de cada línea se atribuye a sus albaranes más recientes.">
          <table className="tabla-ficha">
            <thead>
              <tr><th>Albarán</th><th>Fecha</th><th>Pedido</th><th>Referencia</th><th className="num">Base</th></tr>
            </thead>
            <tbody>
              {c.albaranes.map((a) => (
                <tr key={a.albaranId}>
                  <td><Enlace a={`/albaranes-compra/${a.albaranId}`} className="mono">{a.numeroCompleto}</Enlace></td>
                  <td>{fecha(a.fecha)}</td>
                  <td>{a.pedidoId ? <Enlace a={`/pedidos-compra/${a.pedidoId}`} className="mono">{a.pedidoNumero}</Enlace> : <span className="mono">{a.pedidoNumero}</span>}</td>
                  <td className="texto">{a.referencia ?? "—"}</td>
                  <td className="num">{eur(a.base)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </Seccion>

        <UltimasFacturas a={s.actividad} titulo="Últimas facturas recibidas" />
      </div>
    </>
  );
}
