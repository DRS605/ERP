import { useEffect, useState } from "react";
import { useNavigate } from "react-router-dom";
import { api } from "../lib/cliente";
import { eur, fecha } from "../lib/format";
import { ESTADOS_RIESGO } from "../components/RiesgoCliente";
import type { Comercial } from "../lib/comerciales";
import type { Zona } from "../lib/zonas";
import type { TipoTercero } from "../lib/tiposTercero";
import type { EstadoRiesgo } from "../lib/tipos";
import {
  AGRUPACIONES,
  ESTADOS_FILTRO,
  ORDENES,
  SIN_ASIGNAR,
  consultaRiesgo,
  descargarInformeRiesgo,
  filtrosRiesgoIniciales,
  nombreArchivoRiesgo,
  numeroDeCampo,
  type AgrupacionRiesgo,
  type FiltrosRiesgo,
  type GrupoInformeRiesgo,
  type InformeRiesgoClientes,
  type LineaInformeRiesgo,
  type OrdenRiesgo,
  type TotalesInformeRiesgo,
} from "../lib/riesgoClientes";

interface Opcion {
  id: string;
  nombre: string;
}

const porcentaje = (n: number | null) => (n == null ? "—" : `${n.toLocaleString("es-ES", { minimumFractionDigits: 1, maximumFractionDigits: 1 })} %`);
const campoInvalido = (texto: string) => texto.trim() !== "" && (numeroDeCampo(texto) == null || (numeroDeCampo(texto) ?? 0) < 0);

/**
 * Qué se ve: comercial y zona van bajo el nombre del cliente y sobran si se agrupa por ellos; las columnas de lo servido
 * y lo pedido, solo si suman al riesgo o hay importes.
 */
interface Columnas {
  comercial: boolean;
  zona: boolean;
  servido: boolean;
  pedido: boolean;
}

function columnasDe(informe: InformeRiesgoClientes): Columnas {
  return {
    comercial: informe.agrupacion !== "Comercial",
    zona: informe.agrupacion !== "Zona",
    servido: informe.incluyeServidoSinFacturar || informe.totales.servidoSinFacturar !== 0,
    pedido: informe.incluyePedidosSinServir || informe.totales.pedidoSinServir !== 0,
  };
}

const numeroColumnas = (c: Columnas) => 9 + (c.servido ? 1 : 0) + (c.pedido ? 1 : 0);

/** Cabecera de la columna del cliente: dice qué lleva la segunda línea. */
function tituloCliente(c: Columnas) {
  const debajo = [c.comercial ? "comercial" : null, c.zona ? "zona" : null].filter(Boolean).join(" · ");
  return debajo ? `Cliente / ${debajo}` : "Cliente";
}

/**
 * Informe de riesgo de clientes (T7e2b): riesgo, vencido y consumo del límite de cada cliente, filtrado por comercial,
 * zona, tipo, estado, vencido, límite, bloqueos y bajas, agrupado con subtotales, con su impreso y su exportación.
 * Pulsar un cliente abre su ficha en la pestaña Situación.
 */
export function RiesgoClientes() {
  const navegar = useNavigate();
  const [f, setF] = useState<FiltrosRiesgo>(filtrosRiesgoIniciales);
  const [informe, setInforme] = useState<InformeRiesgoClientes | null>(null);
  const [error, setError] = useState("");
  const [comerciales, setComerciales] = useState<Opcion[]>([]);
  const [zonas, setZonas] = useState<Opcion[]>([]);
  const [tipos, setTipos] = useState<Opcion[]>([]);
  const [descargando, setDescargando] = useState<"pdf" | "csv" | null>(null);

  const consulta = consultaRiesgo(f);
  const camposMal = campoInvalido(f.riesgoMinimo) || campoInvalido(f.diasMinimo);

  useEffect(() => {
    let vivo = true;
    void Promise.all([
      api.get<Comercial[]>("/comerciales").catch(() => [] as Comercial[]),
      api.get<Zona[]>("/zonas-reparto").catch(() => [] as Zona[]),
      api.get<TipoTercero[]>("/tipos-tercero").catch(() => [] as TipoTercero[]),
    ]).then(([c, z, t]) => {
      if (!vivo) return;
      setComerciales((c ?? []).map((x) => ({ id: x.id, nombre: x.activo ? x.nombre : `${x.nombre} (baja)` })));
      setZonas((z ?? []).map((x) => ({ id: x.id, nombre: x.activa ? x.nombre : `${x.nombre} (baja)` })));
      setTipos((t ?? []).filter((x) => x.ambito !== "Proveedor").map((x) => ({ id: x.nombre, nombre: x.activo ? x.nombre : `${x.nombre} (baja)` })));
    });
    return () => {
      vivo = false;
    };
  }, []);

  useEffect(() => {
    if (camposMal) return;
    let vivo = true;
    api
      .get<InformeRiesgoClientes>(`/informes/riesgo-clientes${consulta}`)
      .then((r) => {
        if (!vivo) return;
        setInforme(r ?? null);
        setError("");
      })
      .catch((e: Error) => vivo && setError(e.message || "No se pudo cargar el informe."));
    return () => {
      vivo = false;
    };
  }, [consulta, camposMal]);

  const cambiar = <K extends keyof FiltrosRiesgo>(clave: K, valor: FiltrosRiesgo[K]) => setF((x) => ({ ...x, [clave]: valor }));
  const alternarEstado = (e: EstadoRiesgo) =>
    setF((x) => ({ ...x, estados: x.estados.includes(e) ? x.estados.filter((y) => y !== e) : [...x.estados, e] }));
  const hayFiltros = consulta !== "" && consultaRiesgo({ ...f, agrupar: "Ninguna", orden: "Consumo" }) !== "";

  async function descargar(formato: "pdf" | "csv") {
    if (!informe) return;
    setDescargando(formato);
    setError("");
    try {
      await descargarInformeRiesgo(formato, consulta, nombreArchivoRiesgo(informe.aLaFecha, formato));
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "pdf" ? "No se pudo generar el PDF." : "No se pudo exportar el informe.");
    } finally {
      setDescargando(null);
    }
  }

  const abrir = (l: LineaInformeRiesgo) => navegar(`/clientes/${l.clienteId}?pestana=situacion`);

  return (
    <div className="informe-riesgo">
      <div className="cabecera-lista">
        <h1>Riesgo de clientes</h1>
        <div className="acciones-lista">
          <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={!informe || descargando !== null || camposMal}>
            {descargando === "csv" ? "Exportando…" : "Exportar CSV"}
          </button>
          <button type="button" className="btn" onClick={() => void descargar("pdf")} disabled={!informe || descargando !== null || camposMal}>
            {descargando === "pdf" ? "Generando…" : "Imprimir"}
          </button>
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros del informe">
        <div className="rejilla-filtros">
          <div className="campo">
            <label htmlFor="rc_comercial">Comercial</label>
            <select id="rc_comercial" value={f.comercial} onChange={(e) => cambiar("comercial", e.target.value)}>
              <option value="">Todos</option>
              <option value={SIN_ASIGNAR}>Sin comercial</option>
              {comerciales.map((c) => <option key={c.id} value={c.id}>{c.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="rc_zona">Zona de reparto</label>
            <select id="rc_zona" value={f.zona} onChange={(e) => cambiar("zona", e.target.value)}>
              <option value="">Todas</option>
              <option value={SIN_ASIGNAR}>Sin zona</option>
              {zonas.map((z) => <option key={z.id} value={z.id}>{z.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="rc_tipo">Tipo de cliente</label>
            <select id="rc_tipo" value={f.tipo} onChange={(e) => cambiar("tipo", e.target.value)}>
              <option value="">Todos</option>
              <option value={SIN_ASIGNAR}>Sin tipo</option>
              {tipos.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="rc_riesgo">Riesgo desde (€)</label>
            <input id="rc_riesgo" inputMode="decimal" value={f.riesgoMinimo} aria-invalid={campoInvalido(f.riesgoMinimo)}
              onChange={(e) => cambiar("riesgoMinimo", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="rc_dias">Vencido desde (días)</label>
            <input id="rc_dias" inputMode="numeric" value={f.diasMinimo} aria-invalid={campoInvalido(f.diasMinimo)}
              onChange={(e) => cambiar("diasMinimo", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="rc_agrupar">Agrupar por</label>
            <select id="rc_agrupar" value={f.agrupar} onChange={(e) => cambiar("agrupar", e.target.value as AgrupacionRiesgo)}>
              {AGRUPACIONES.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="rc_orden">Ordenar por</label>
            <select id="rc_orden" value={f.orden} onChange={(e) => cambiar("orden", e.target.value as OrdenRiesgo)}>
              {ORDENES.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
            </select>
          </div>
        </div>
        <div className="opciones-riesgo">
          <div className="segmentado" role="group" aria-label="Estado del riesgo">
            {ESTADOS_FILTRO.map((e) => (
              <button key={e.valor} type="button" className={f.estados.includes(e.valor) ? "activo" : ""} aria-pressed={f.estados.includes(e.valor)}
                onClick={() => alternarEstado(e.valor)}>
                {e.nombre}
              </button>
            ))}
          </div>
          <label className="casilla"><input type="checkbox" checked={f.soloVencido} onChange={(e) => cambiar("soloVencido", e.target.checked)} />Con vencido</label>
          <label className="casilla"><input type="checkbox" checked={f.soloLimite} onChange={(e) => cambiar("soloLimite", e.target.checked)} />Con límite</label>
          <label className="casilla"><input type="checkbox" checked={f.soloBloqueados} onChange={(e) => cambiar("soloBloqueados", e.target.checked)} />Con bloqueo o aviso</label>
          <label className="casilla"><input type="checkbox" checked={f.bajas} onChange={(e) => cambiar("bajas", e.target.checked)} />Incluir bajas</label>
          {hayFiltros && (
            <button type="button" className="btn small ghost" onClick={() => setF((x) => ({ ...filtrosRiesgoIniciales(), agrupar: x.agrupar, orden: x.orden }))}>
              Quitar filtros
            </button>
          )}
        </div>
      </section>

      {camposMal && <p className="aviso error" role="alert">El riesgo y los días tienen que ser números positivos.</p>}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {informe === null && !error && <p className="vacio-ficha">Cargando…</p>}
      {informe && <CuerpoInforme informe={informe} onAbrir={abrir} />}
    </div>
  );
}

function Cifra({ titulo, valor, detalle, tono }: { titulo: string; valor: string; detalle?: string; tono?: "neg" | "warn" }) {
  return (
    <div className="cifra-riesgo">
      <span className="cifra-titulo">{titulo}</span>
      <strong className={tono ? `cifra-valor ${tono}` : "cifra-valor"}>{valor}</strong>
      {detalle && <span className="cifra-detalle">{detalle}</span>}
    </div>
  );
}

function CuerpoInforme({ informe, onAbrir }: { informe: InformeRiesgoClientes; onAbrir: (l: LineaInformeRiesgo) => void }) {
  const t = informe.totales;
  const c = columnasDe(informe);
  const agrupado = informe.agrupacion !== "Ninguna";
  const notaNoSuma = [!informe.incluyeServidoSinFacturar && c.servido ? "lo servido sin facturar" : null, !informe.incluyePedidosSinServir && c.pedido ? "lo pedido sin servir" : null]
    .filter(Boolean)
    .join(" y ");
  return (
    <>
      <div className="cifras-riesgo cifras-informe" aria-label="Cifras del informe">
        <Cifra titulo="Clientes" valor={String(t.clientes)} detalle={`A ${fecha(informe.aLaFecha)}`} />
        <Cifra titulo="Riesgo" valor={eur(t.riesgo)} detalle={t.limite > 0 ? `Límites concedidos: ${eur(t.limite)}` : undefined} />
        <Cifra titulo="Vencido" valor={eur(t.vencido)} tono={t.vencido > 0 ? "neg" : undefined} detalle={`${t.conVencido} ${t.conVencido === 1 ? "cliente" : "clientes"}`} />
        <Cifra titulo="Límite superado" valor={String(t.superados)} tono={t.superados > 0 ? "neg" : undefined} detalle={`Cerca del límite: ${t.cercaDelLimite}`} />
        <Cifra titulo="Con bloqueo o aviso" valor={String(t.bloqueados)} tono={t.bloqueados > 0 ? "warn" : undefined} />
      </div>

      <section className="tarjeta-lista tarjeta-seccion">
        {t.clientes === 0 ? (
          <p className="vacio-ficha">Ningún cliente cumple los filtros.</p>
        ) : (
          <div className="tabla-desplazable">
            <table className="tabla-ficha tabla-clic tabla-riesgo" aria-label="Riesgo de clientes">
              <thead>
                <tr>
                  <th>Código</th>
                  <th>{tituloCliente(c)}</th>
                  <th className="num">Límite</th>
                  <th className="num">Vencido</th>
                  <th className="num">Por vencer</th>
                  {c.servido && <th className="num" title="Albaranes servidos y aún sin facturar">Sin facturar{!informe.incluyeServidoSinFacturar && " *"}</th>}
                  {c.pedido && <th className="num" title="Pedidos confirmados aún sin servir">Sin servir{!informe.incluyePedidosSinServir && " *"}</th>}
                  <th className="num">Riesgo</th>
                  <th className="num">Disponible</th>
                  <th className="num">Consumo</th>
                  <th>Estado</th>
                </tr>
              </thead>
              {informe.grupos.map((g) => (
                <Grupo key={g.clave} grupo={g} columnas={c} agrupado={agrupado} onAbrir={onAbrir} />
              ))}
              <tfoot>
                <FilaTotales titulo={`Total · ${t.clientes} ${t.clientes === 1 ? "cliente" : "clientes"}`} totales={t} columnas={c} />
              </tfoot>
            </table>
          </div>
        )}
        {notaNoSuma && <p className="nota-campo">* Se muestra {notaNoSuma}, pero no suma al riesgo según los parámetros de la empresa.</p>}
      </section>
    </>
  );
}

function Grupo({ grupo, columnas, agrupado, onAbrir }: { grupo: GrupoInformeRiesgo; columnas: Columnas; agrupado: boolean; onAbrir: (l: LineaInformeRiesgo) => void }) {
  const n = grupo.totales.clientes;
  return (
    <tbody aria-label={agrupado ? grupo.nombre : undefined}>
      {agrupado && (
        <tr className="fila-grupo">
          <th colSpan={numeroColumnas(columnas)} scope="rowgroup">
            {grupo.nombre} <span className="cuenta-grupo">{n} {n === 1 ? "cliente" : "clientes"}</span>
          </th>
        </tr>
      )}
      {grupo.clientes.map((l) => (
        <FilaCliente key={l.clienteId} l={l} columnas={columnas} onAbrir={onAbrir} />
      ))}
      {agrupado && <FilaTotales titulo={`Total ${grupo.nombre}`} totales={grupo.totales} columnas={columnas} subtotal />}
    </tbody>
  );
}

function FilaCliente({ l, columnas: c, onAbrir }: { l: LineaInformeRiesgo; columnas: Columnas; onAbrir: (l: LineaInformeRiesgo) => void }) {
  const estado = ESTADOS_RIESGO[l.estado];
  const detalle = [c.comercial ? l.comercial ?? "Sin comercial" : null, c.zona ? l.zona ?? "Sin zona" : null].filter(Boolean).join(" · ");
  return (
    <tr onClick={() => onAbrir(l)}>
      <td className="mono">{l.codigo ?? "—"}</td>
      <td className="texto">
        <button type="button" className="enlace" onClick={(e) => { e.stopPropagation(); onAbrir(l); }} aria-label={`Abrir la situación de ${l.nombre}`}>
          {l.nombre}
        </button>
        {!l.activo && <span className="pill">Baja</span>}
        {detalle && <span className="detalle-cliente">{detalle}</span>}
      </td>
      <td className="num">{l.limite != null && l.limite > 0 ? eur(l.limite) : "Sin límite"}</td>
      <td className={l.vencido > 0 ? "num neg" : "num"}>
        {eur(l.vencido)}
        {l.diasVencido > 0 && <span className="pill err">{l.diasVencido} d</span>}
      </td>
      <td className="num">{eur(l.porVencer)}</td>
      {c.servido && <td className="num">{eur(l.servidoSinFacturar)}</td>}
      {c.pedido && <td className="num">{eur(l.pedidoSinServir)}</td>}
      <td className="num"><strong>{eur(l.riesgo)}</strong></td>
      <td className={l.disponible != null && l.disponible < 0 ? "num neg" : "num"}>{l.disponible == null ? "—" : eur(l.disponible)}</td>
      <td className="num">{porcentaje(l.porcentajeConsumido)}</td>
      <td>
        {l.estado !== "SinLimite" && <span className={`pill ${estado.clase}`}>{estado.nombre}</span>}
        {l.bloqueo && (
          <span className={l.bloqueo === "Bloqueo" ? "pill err" : "pill warn"} title={l.motivoBloqueo ?? undefined}>
            {l.bloqueo === "Bloqueo" ? "Bloqueado" : "Aviso"}
          </span>
        )}
      </td>
    </tr>
  );
}

function FilaTotales({ titulo, totales: t, columnas: c, subtotal }: { titulo: string; totales: TotalesInformeRiesgo; columnas: Columnas; subtotal?: boolean }) {
  return (
    <tr className={subtotal ? "fila-subtotal" : "fila-total"}>
      <td colSpan={2}>{titulo}</td>
      <td className="num">{t.limite > 0 ? eur(t.limite) : "—"}</td>
      <td className="num">{eur(t.vencido)}</td>
      <td className="num">{eur(t.porVencer)}</td>
      {c.servido && <td className="num">{eur(t.servidoSinFacturar)}</td>}
      {c.pedido && <td className="num">{eur(t.pedidoSinServir)}</td>}
      <td className="num"><strong>{eur(t.riesgo)}</strong></td>
      <td colSpan={2} />
      <td>{t.superados > 0 ? `${t.superados} ${t.superados === 1 ? "superado" : "superados"}` : ""}</td>
    </tr>
  );
}
