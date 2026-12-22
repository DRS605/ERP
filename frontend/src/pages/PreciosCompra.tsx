import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { eurPrecio, fecha } from "../lib/format";
import { hoyIso } from "../lib/cartasPorte";
import type { Familia } from "../lib/familias";
import { descargarListado, SIN_ASIGNAR } from "../lib/listadoTerceros";
import { textoDescuento } from "../lib/pedidosCompra";
import {
  AGRUPACIONES, claveCondicion, consultaPrecios, cuantosPrecios, filtrosPreciosIniciales, hayFiltrosPrecios, ORDENES_PRECIOS, porcentaje, porUnidad, SITUACIONES, vigencia,
  type AgrupacionPrecios, type FiltrosPrecios, type OrdenPrecios, type PrecioCompra, type PreciosCompra as Datos,
} from "../lib/preciosCompra";
import { enDivisa, ORIGENES_PRECIO } from "../lib/proveedoresArticulo";
import { cantidadCon } from "../lib/unidades";
import { ImportarTarifaProveedor } from "../components/ImportarTarifaProveedor";
import { ModificarPreciosCompra } from "../components/ModificarPreciosCompra";

type ProveedorLista = { id: string; nombre: string; activo?: boolean };

/**
 * Precios de compra (A5c): lo que cuesta cada artículo en cada proveedor un día, con sus tramos, lo que ha subido, quién lo da más
 * barato y la última compra. Desde aquí se cambian los precios en bloque y se importa la tarifa de un proveedor.
 */
export function PreciosCompra() {
  const navegar = useNavigate();
  const [parametros] = useSearchParams();
  const proveedorUrl = parametros.get("proveedor") ?? "";
  const [f, setF] = useState<FiltrosPrecios>(() => filtrosPreciosIniciales(proveedorUrl));
  const [datos, setDatos] = useState<Datos | null>(null);
  const [error, setError] = useState("");
  const [mensaje, setMensaje] = useState("");
  const [version, setVersion] = useState(0);
  const [proveedores, setProveedores] = useState<ProveedorLista[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<"modificar" | "importar" | null>(null);
  const [descargando, setDescargando] = useState<"pdf" | "csv" | null>(null);
  const consulta = consultaPrecios(f);
  const gestiona = sesion.tienePermiso("producto.gestionar");
  const exporta = sesion.tienePermiso("datos.exportar");

  useEffect(() => setF((x) => (x.proveedor === proveedorUrl ? x : { ...x, proveedor: proveedorUrl })), [proveedorUrl]);

  useEffect(() => {
    let vivo = true;
    void Promise.all([
      api.get<ProveedorLista[]>("/proveedores").catch(() => []),
      api.get<Familia[]>("/familias").catch(() => []),
    ]).then(([p, fa]) => {
      if (!vivo) return;
      setProveedores(p ?? []);
      setFamilias(fa ?? []);
    });
    return () => {
      vivo = false;
    };
  }, []);

  useEffect(() => {
    let vivo = true;
    const espera = setTimeout(() => {
      api.get<Datos>(`/informes/precios-compra${consulta}`)
        .then((r) => {
          if (!vivo) return;
          setDatos(r ?? null);
          setError("");
          // Solo siguen elegidos los que se ven: así no se cambia el precio de algo que no está delante.
          const visibles = new Set((r?.grupos ?? []).flatMap((g) => g.precios.map(claveCondicion)));
          setElegidos((prev) => new Set([...prev].filter((c) => visibles.has(c))));
        })
        .catch((e: Error) => vivo && setError(e.message || "No se pudieron cargar los precios."));
    }, 250);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [consulta, version]);

  const cambiar = <K extends keyof FiltrosPrecios>(clave: K, valor: FiltrosPrecios[K]) => setF((x) => ({ ...x, [clave]: valor }));
  const todos = useMemo(() => (datos?.grupos ?? []).flatMap((g) => g.precios), [datos]);
  const condiciones = useMemo(() => todos.filter((p) => elegidos.has(claveCondicion(p))).map((p) => ({ productoId: p.productoId, proveedorId: p.proveedorId, proveedor: p.proveedor })), [todos, elegidos]);

  function marcar(claves: string[], marcado: boolean) {
    setElegidos((prev) => {
      const s = new Set(prev);
      claves.forEach((c) => (marcado ? s.add(c) : s.delete(c)));
      return s;
    });
  }

  function hecho(texto: string) {
    setDialogo(null);
    setMensaje(texto);
    setElegidos(new Set());
    setVersion((v) => v + 1);
  }

  async function descargar(formato: "pdf" | "csv") {
    setDescargando(formato);
    setError("");
    try {
      await descargarListado(`/informes/precios-compra/${formato}${consulta}`, `precios-compra-${(datos?.dia ?? hoyIso()).replace(/-/g, "")}.${formato}`);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "csv" ? "No se pudieron exportar los precios." : "No se pudo generar el PDF.");
    } finally {
      setDescargando(null);
    }
  }

  return (
    <div className="precios-compra">
      <div className="cabecera-lista">
        <h1>Precios de compra</h1>
        <div className="acciones-lista">
          {exporta && (
            <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={!datos || descargando !== null}>{descargando === "csv" ? "Exportando…" : "Exportar CSV"}</button>
          )}
          <button type="button" className="btn secondary" onClick={() => void descargar("pdf")} disabled={!datos || descargando !== null}>{descargando === "pdf" ? "Generando…" : "Imprimir"}</button>
          {gestiona && todos.length > 0 && (
            <label className="casilla solo-movil">
              <Marca claves={todos.map(claveCondicion)} elegidos={elegidos} onMarcar={marcar} etiqueta="Elegir todos los precios" />
              Elegir todos
            </label>
          )}
          {gestiona && <button type="button" className="btn secondary" onClick={() => setDialogo("importar")}>Importar tarifa</button>}
          {gestiona && (
            <button type="button" className="btn" onClick={() => setDialogo("modificar")} disabled={condiciones.length === 0} title={condiciones.length === 0 ? "Marca antes los precios en la lista" : undefined}>
              Modificar precios{condiciones.length > 0 && <span className="cuenta">{condiciones.length}</span>}
            </button>
          )}
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros de los precios">
        <div className="clase-listado">
          <div className="campo campo-busqueda">
            <input id="pc_texto" type="search" aria-label="Buscar" placeholder="Buscar" value={f.texto} onChange={(e) => cambiar("texto", e.target.value)} />
          </div>
          <div className="opciones-riesgo">
            <label className="casilla">
              <input type="checkbox" checked={f.soloHabituales} onChange={(e) => cambiar("soloHabituales", e.target.checked)} />
              Solo el proveedor habitual
            </label>
            <label className="casilla">
              <input type="checkbox" checked={f.incluirBajas} onChange={(e) => cambiar("incluirBajas", e.target.checked)} />
              Incluir las bajas
            </label>
          </div>
        </div>
        <div className="rejilla-filtros">
          <div className="campo">
            <label htmlFor="pc_dia">Precios del día</label>
            <input id="pc_dia" type="date" value={f.dia} onChange={(e) => cambiar("dia", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="pc_proveedor">Proveedor</label>
            <select id="pc_proveedor" value={f.proveedor} onChange={(e) => cambiar("proveedor", e.target.value)}>
              <option value="">Todos</option>
              {proveedores.map((p) => <option key={p.id} value={p.id}>{p.nombre}{p.activo === false ? " (baja)" : ""}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="pc_familia">Familia</label>
            <select id="pc_familia" value={f.familia} onChange={(e) => cambiar("familia", e.target.value)}>
              <option value="">Todas</option>
              <option value={SIN_ASIGNAR}>Sin familia</option>
              {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="pc_agrupar">Agrupar por</label>
            <select id="pc_agrupar" value={f.agrupar} onChange={(e) => cambiar("agrupar", e.target.value as AgrupacionPrecios)}>
              {AGRUPACIONES.map((a) => <option key={a.valor} value={a.valor}>{a.nombre}</option>)}
            </select>
          </div>
          <div className="campo">
            <label htmlFor="pc_orden">Ordenar por</label>
            <select id="pc_orden" value={f.orden} onChange={(e) => cambiar("orden", e.target.value as OrdenPrecios)}>
              {ORDENES_PRECIOS.map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
            </select>
          </div>
        </div>
        <div className="opciones-riesgo">
          <div className="segmentado situaciones-precio" role="group" aria-label="Situación">
            {SITUACIONES.map((s) => (
              <button key={s.valor} type="button" className={f.situacion === s.valor ? "activo" : ""} aria-pressed={f.situacion === s.valor} onClick={() => cambiar("situacion", s.valor)}>
                {s.nombre}{datos && <> <span className="cuenta">{datos.resumen[s.cuenta]}</span></>}
              </button>
            ))}
          </div>
          {hayFiltrosPrecios(f) && (
            <button type="button" className="btn small ghost" onClick={() => setF((x) => ({ ...filtrosPreciosIniciales(), agrupar: x.agrupar, orden: x.orden }))}>Quitar filtros</button>
          )}
        </div>
      </section>

      {mensaje && <p className="aviso" role="status">{mensaje}</p>}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {!datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && (
        <section className="tarjeta-lista tarjeta-seccion">
          {todos.length === 0 ? (
            <p className="vacio-ficha">Ningún precio cumple los filtros.</p>
          ) : (
            <TablaPrecios datos={datos} elegidos={gestiona ? elegidos : null} onMarcar={marcar} onAbrir={(p) => navegar(`/productos/${p.productoId}?pestana=proveedores`)} />
          )}
        </section>
      )}
      {dialogo === "modificar" && <ModificarPreciosCompra condiciones={condiciones} onCerrar={() => setDialogo(null)} onAplicado={hecho} />}
      {dialogo === "importar" && (
        <ImportarTarifaProveedor proveedores={proveedores.filter((p) => p.activo !== false)} proveedorId={f.proveedor} onCerrar={() => setDialogo(null)}
          onAplicada={(texto, proveedor) => { cambiar("proveedor", proveedor); hecho(texto); }} />
      )}
    </div>
  );
}

function TablaPrecios({ datos, elegidos, onMarcar, onAbrir }: {
  datos: Datos; elegidos: Set<string> | null; onMarcar: (claves: string[], marcado: boolean) => void; onAbrir: (p: PrecioCompra) => void;
}) {
  const verArticulo = datos.agrupacion !== "Articulo";
  const verProveedor = datos.agrupacion !== "Proveedor";
  const columnas = 7 + (elegidos ? 1 : 0) + (verArticulo ? 1 : 0) + (verProveedor ? 1 : 0);
  const claves = datos.grupos.flatMap((g) => g.precios.map(claveCondicion));
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-clic tabla-riesgo tabla-precios" aria-label="Precios de compra">
        <thead>
          <tr>
            {elegidos && <th className="marca-precio"><Marca claves={claves} elegidos={elegidos} onMarcar={onMarcar} etiqueta="Elegir todos" /></th>}
            {verArticulo && <th>Artículo</th>}
            {verProveedor && <th>Proveedor</th>}
            <th>Su referencia</th>
            <th className="num">Precio</th>
            <th className="num">Neto</th>
            <th className="num">Por unidad</th>
            <th className="num">Variación</th>
            <th>Vigencia</th>
            <th className="num">Última compra</th>
          </tr>
        </thead>
        {datos.grupos.map((g) => (
          <tbody key={g.clave} aria-label={datos.agrupacion === "Ninguna" ? undefined : g.nombre}>
            {datos.agrupacion !== "Ninguna" && (
              <tr className="fila-grupo">
                {elegidos && <th className="marca-precio"><Marca claves={g.precios.map(claveCondicion)} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Elegir los de ${g.nombre}`} /></th>}
                <th colSpan={columnas - (elegidos ? 1 : 0)} scope="rowgroup">{g.nombre} <span className="cuenta-grupo">{cuantosPrecios(g.precios.length)}</span></th>
              </tr>
            )}
            {g.precios.map((p) => (
              <FilaPrecioCompra key={claveCondicion(p)} p={p} verArticulo={verArticulo} verProveedor={verProveedor} elegidos={elegidos} onMarcar={onMarcar} onAbrir={onAbrir} />
            ))}
          </tbody>
        ))}
      </table>
    </div>
  );
}

function Marca({ claves, elegidos, onMarcar, etiqueta }: { claves: string[]; elegidos: Set<string>; onMarcar: (claves: string[], marcado: boolean) => void; etiqueta: string }) {
  const marcadas = claves.filter((c) => elegidos.has(c)).length;
  return (
    <input type="checkbox" aria-label={etiqueta} checked={claves.length > 0 && marcadas === claves.length} ref={(x) => { if (x) x.indeterminate = marcadas > 0 && marcadas < claves.length; }}
      onChange={(e) => onMarcar(claves, e.target.checked)} />
  );
}

function FilaPrecioCompra({ p, verArticulo, verProveedor, elegidos, onMarcar, onAbrir }: {
  p: PrecioCompra; verArticulo: boolean; verProveedor: boolean; elegidos: Set<string> | null; onMarcar: (claves: string[], marcado: boolean) => void; onAbrir: (p: PrecioCompra) => void;
}) {
  const escalado = p.tramos.length > 1 || (p.tramos[0]?.cantidadDesde ?? 0) > 0;
  const bajas = !p.vigente && <span className="pill">Baja</span>;
  const abrir = (texto: string) => (
    <button type="button" className="enlace" onClick={(e) => { e.stopPropagation(); onAbrir(p); }} aria-label={`Abrir los proveedores de ${p.articulo}`}>{texto}</button>
  );
  return (
    <tr onClick={() => onAbrir(p)}>
      {elegidos && (
        <td className="marca-precio" onClick={(e) => e.stopPropagation()}>
          <Marca claves={[claveCondicion(p)]} elegidos={elegidos} onMarcar={onMarcar} etiqueta={`Elegir ${p.articulo} de ${p.proveedor}`} />
        </td>
      )}
      {verArticulo && (
        <td className="texto">
          {abrir(p.articulo)}{!verProveedor && bajas}
          {p.referencia && <span className="detalle-cliente mono">{p.referencia}</span>}
        </td>
      )}
      {verProveedor && (
        <td className="texto" data-titulo={verArticulo ? "Proveedor" : undefined}>
          {verArticulo ? p.proveedor : abrir(p.proveedor)}{p.habitual && <span className="pill info">Habitual</span>}{bajas}
        </td>
      )}
      <td className="mono" data-titulo="Su referencia">{p.referenciaProveedor ?? "—"}</td>
      <td className="num" data-titulo="Precio">
        {p.tramos.length === 0 ? <span className="mal">Sin precio</span> : p.tramos.map((t, i) => (
          <span key={t.cantidadDesde} className="linea-tramo">
            {escalado && <span className="desde-tramo">{t.cantidadDesde > 0 ? `${cantidadCon(t.cantidadDesde, p.unidadPedido)} o más` : `Menos de ${cantidadCon(p.tramos[i + 1]?.cantidadDesde ?? 0, p.unidadPedido)}`}</span>}
            <span>{enDivisa(t.precio, p.divisa)}</span>
          </span>
        ))}
        {p.tramos.length > 0 && <span className="detalle-cliente">por {porUnidad(p.precioPor, p.unidadPrecio)}</span>}
      </td>
      <td className="num" data-titulo="Neto">
        {p.tramos.map((t) => {
          const dto = textoDescuento(t.descuento, t.descuento2);
          return <span key={t.cantidadDesde} className="linea-tramo">{dto && <span className="desde-tramo">−{dto} %</span>}<span>{enDivisa(t.neto, p.divisa)}</span></span>;
        })}
      </td>
      <td className="num" data-titulo="Por unidad">
        {p.precioBase !== null ? <><strong>{eurPrecio(p.precioBase)}</strong><span className="detalle-cliente">por {p.unidadBase}</span></> : p.faltaCambio ? <span className="mal">Sin cambio de {p.divisa}</span> : "—"}
        {p.mejor && <span className="detalle-cliente bien">El más barato</span>}
        {p.masBarato && <span className="detalle-cliente mal" title={`Cuesta un ${porcentaje(p.diferencia ?? 0)} más que en ${p.masBarato}`}>{porcentaje(p.diferencia ?? 0)} que {p.masBarato}</span>}
      </td>
      <td className="num" data-titulo="Variación">
        {p.variacion === null ? "—" : <span className={p.variacion > 0 ? "neg" : p.variacion < 0 ? "bien" : undefined}>{porcentaje(p.variacion)}</span>}
        {p.anteriorBase !== null && p.variacion !== 0 && <span className="detalle-cliente">antes {eurPrecio(p.anteriorBase)}</span>}
      </td>
      <td data-titulo="Vigencia">
        {vigencia(p.desde, p.hasta) || "—"}
        {p.origen && p.origen !== "Manual" && <span className="detalle-cliente" title={p.documento ?? undefined}>{ORIGENES_PRECIO[p.origen]}</span>}
        {p.proximoDesde && p.proximoNeto !== null && <span className="detalle-cliente">{enDivisa(p.proximoNeto, p.divisa)} el {fecha(p.proximoDesde)}</span>}
      </td>
      <td className="num" data-titulo="Última compra">
        {p.ultimaCompra ? <>{eurPrecio(p.ultimaCompra.precio)}<span className="detalle-cliente" title={p.ultimaCompra.documento ?? undefined}>{fecha(p.ultimaCompra.fecha)}</span></> : "—"}
      </td>
    </tr>
  );
}
