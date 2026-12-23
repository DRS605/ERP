import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { fecha } from "../lib/format";
import type { Familia } from "../lib/familias";
import { useMarcas } from "../lib/marcas";
import { descargarListado, SIN_ASIGNAR } from "../lib/listadoTerceros";
import { cuantosPrecios, porcentaje, porUnidad } from "../lib/preciosCompra";
import {
  consultaVenta, deDondeSale, deLaRuta, faltaElegir, filtrosVentaIniciales, hayFiltrosVenta, ORDENES_VENTA, PARAMETRO, situacionesVenta,
  type DeQuien, type FiltrosVenta, type ListaPrecios, type OrdenVenta, type PrecioLista,
} from "../lib/listaPrecios";
import { enDivisa } from "../lib/proveedoresArticulo";
import type { Tarifa } from "../lib/tarifas";
import type { TipoTercero } from "../lib/tiposTercero";
import { cantidadCon } from "../lib/unidades";
import { BuscadorCliente } from "../components/BuscadorCliente";
import { CatalogoArticulos } from "../components/CatalogoArticulos";
import { EnviarCorreo } from "../components/EnviarCorreo";

const lista = <T,>(ruta: string) => api.get<T[]>(ruta).then((l) => (Array.isArray(l) ? l : [])).catch(() => [] as T[]);

/**
 * Precios de venta (A6c2): la lista de precios de una tarifa, de un cliente o de un tipo de cliente un día, para verla, imprimirla,
 * mandarla por correo o llevarla a Excel, y lo que ha cambiado respecto a otro día.
 */
export function PreciosVenta() {
  const navegar = useNavigate();
  const [parametros, setParametros] = useSearchParams();
  const ruta = deLaRuta(parametros);
  const [f, setF] = useState<FiltrosVenta>(() => filtrosVentaIniciales(ruta.de, ruta.id));
  const [datos, setDatos] = useState<ListaPrecios | null>(null);
  const [error, setError] = useState("");
  const [mensaje, setMensaje] = useState("");
  const [tarifas, setTarifas] = useState<Tarifa[]>([]);
  const [tipos, setTipos] = useState<TipoTercero[]>([]);
  const [familias, setFamilias] = useState<Familia[]>([]);
  const marcas = (useMarcas() ?? []).filter((m) => m.articulos > 0);
  const [impreso, setImpreso] = useState({ codigoBarras: false, soloNeto: false });
  const [ocupado, setOcupado] = useState<"pdf" | "csv" | null>(null);
  const [emails, setEmails] = useState<string[] | null>(null);
  const [catalogo, setCatalogo] = useState(false);
  const [cambiandoCliente, setCambiandoCliente] = useState(false);
  const consulta = consultaVenta(f);
  const falta = faltaElegir(f);
  const exporta = sesion.tienePermiso("datos.exportar");

  useEffect(() => setF((x) => (x.de === ruta.de && x.id === ruta.id ? x : { ...x, de: ruta.de, id: ruta.id, situacion: "Todas" })), [ruta.de, ruta.id]);

  useEffect(() => {
    let vivo = true;
    void Promise.all([lista<Tarifa>("/tarifas?soloActivas=true"), lista<TipoTercero>("/tipos-tercero?ambito=Cliente"), lista<Familia>("/familias")]).then(([ta, ti, fa]) => {
      if (!vivo) return;
      setTarifas(ta);
      setTipos(ti);
      setFamilias(fa);
    });
    return () => {
      vivo = false;
    };
  }, []);

  useEffect(() => {
    if (falta) {
      setDatos(null);
      setError("");
      return;
    }
    let vivo = true;
    const espera = setTimeout(() => {
      api.get<ListaPrecios>(`/informes/precios-venta${consulta}`)
        .then((r) => {
          if (!vivo) return;
          setDatos(r ?? null);
          setError("");
        })
        .catch((e: Error) => {
          if (!vivo) return;
          setDatos(null);
          setError(e.message || "No se pudieron cargar los precios.");
        });
    }, 250);
    return () => {
      vivo = false;
      clearTimeout(espera);
    };
  }, [consulta, falta]);

  const cambiar = <K extends keyof FiltrosVenta>(clave: K, valor: FiltrosVenta[K]) => setF((x) => ({ ...x, [clave]: valor }));
  // De quién es la lista va en la dirección, para poder volver a ella o guardarla.
  function elegir(de: DeQuien, id: string) {
    setMensaje("");
    setCambiandoCliente(false);
    setF((x) => ({ ...x, de, id, situacion: "Todas" }));
    if (id || de === "Tarifa") setParametros(id ? { [PARAMETRO[de]]: id } : {}, { replace: true });
  }
  const situaciones = useMemo(() => situacionesVenta(datos?.de ?? f.de, !!f.comparar), [datos?.de, f.de, f.comparar]);
  const cuantos = (datos?.grupos ?? []).reduce((n, g) => n + g.precios.length, 0);

  const nombreLimpio = () => (datos?.nombre ?? "").normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase().replace(/[^a-z0-9]+/g, "-").replace(/^-|-$/g, "") || "precios";

  async function descargar(formato: "pdf" | "csv") {
    if (!datos) return;
    setOcupado(formato);
    setError("");
    try {
      await descargarListado(`/informes/precios-venta/${formato}${consultaVenta(f, impreso)}`, `tarifa-${nombreLimpio()}-${datos.dia.replace(/-/g, "")}.${formato}`);
    } catch (e) {
      setError(e instanceof Error && e.message ? e.message : formato === "csv" ? "No se pudieron exportar los precios." : "No se pudo generar el PDF.");
    } finally {
      setOcupado(null);
    }
  }

  const susEmails = async () => (f.de === "Cliente" ? (await lista<{ email: string }>(`/clientes/${f.id}/destinatarios?uso=Presupuestos`)).map((d) => d.email) : []);
  async function abrirCorreo() {
    setMensaje("");
    setEmails(await susEmails());
  }

  return (
    <div className="precios-compra">
      <div className="cabecera-lista">
        <h1>Precios de venta</h1>
        <div className="acciones-lista">
          {exporta && <button type="button" className="btn secondary" onClick={() => void descargar("csv")} disabled={!cuantos || ocupado !== null}>{ocupado === "csv" ? "Exportando…" : "Exportar CSV"}</button>}
          {exporta && <button type="button" className="btn secondary" onClick={() => void abrirCorreo()} disabled={!cuantos}>Enviar por correo</button>}
          <button type="button" className="btn secondary" onClick={() => { setMensaje(""); setCatalogo(true); }} disabled={!cuantos}>Catálogo con fotos</button>
          <button type="button" className="btn" onClick={() => void descargar("pdf")} disabled={!cuantos || ocupado !== null}>{ocupado === "pdf" ? "Generando…" : "Imprimir"}</button>
        </div>
      </div>

      <section className="tarjeta-lista tarjeta-seccion filtros-riesgo" aria-label="Filtros de los precios">
        <div className="rejilla-filtros">
          <div className="campo">
            <label htmlFor="pv_de">Precios de</label>
            <select id="pv_de" value={f.de} onChange={(e) => elegir(e.target.value as DeQuien, "")}>
              <option value="Tarifa">Una tarifa</option>
              <option value="Cliente">Un cliente</option>
              <option value="TipoCliente">Un tipo de cliente</option>
            </select>
          </div>
          {f.de === "Tarifa" && (
            <div className="campo">
              <label htmlFor="pv_tarifa">Tarifa</label>
              <select id="pv_tarifa" value={f.id} onChange={(e) => elegir("Tarifa", e.target.value)}>
                <option value="">La de por defecto</option>
                {tarifas.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
              </select>
            </div>
          )}
          {f.de === "TipoCliente" && (
            <div className="campo">
              <label htmlFor="pv_tipo">Tipo de cliente</label>
              <select id="pv_tipo" value={f.id} onChange={(e) => elegir("TipoCliente", e.target.value)}>
                <option value="">—</option>
                {tipos.map((t) => <option key={t.id} value={t.id}>{t.nombre}</option>)}
              </select>
            </div>
          )}
          {f.de === "Cliente" && (
            <div className="campo">
              <label htmlFor="pv_cliente">Cliente</label>
              {f.id && !cambiandoCliente
                ? <button type="button" id="pv_cliente" className="elegido" onClick={() => setCambiandoCliente(true)} title="Elegir otro cliente">{datos?.de === "Cliente" ? datos.nombre : "Cargando…"}</button>
                : <BuscadorCliente id="pv_cliente" autoFocus onElegir={(c) => elegir("Cliente", c.id)} />}
            </div>
          )}
          <div className="campo">
            <label htmlFor="pv_dia">Precios del día</label>
            <input id="pv_dia" type="date" value={f.dia || datos?.dia || ""} onChange={(e) => cambiar("dia", e.target.value)} />
          </div>
          <div className="campo">
            <label htmlFor="pv_comparar">Comparar con el día</label>
            <input id="pv_comparar" type="date" value={f.comparar} onChange={(e) => setF((x) => ({ ...x, comparar: e.target.value, situacion: x.situacion === "Suben" || x.situacion === "Bajan" ? "Todas" : x.situacion }))} />
          </div>
          <div className="campo">
            <label htmlFor="pv_iva">IVA</label>
            <select id="pv_iva" value={f.iva || (datos?.conIva ? "con" : "sin")} onChange={(e) => cambiar("iva", e.target.value as FiltrosVenta["iva"])}>
              <option value="sin">Sin IVA</option>
              <option value="con">Con IVA</option>
            </select>
          </div>
          <div className="campo">
            <label htmlFor="pv_familia">Familia</label>
            <select id="pv_familia" value={f.familia} onChange={(e) => cambiar("familia", e.target.value)}>
              <option value="">Todas</option>
              <option value={SIN_ASIGNAR}>Sin familia</option>
              {familias.map((x) => <option key={x.id} value={x.id}>{x.rutaCompleta || x.nombre}</option>)}
            </select>
          </div>
          {marcas.length > 0 && (
            <div className="campo">
              <label htmlFor="pv_marca">Marca</label>
              <select id="pv_marca" value={f.marca} onChange={(e) => cambiar("marca", e.target.value)}>
                <option value="">Todas</option>
                {marcas.map((x) => <option key={x.id} value={x.id}>{x.nombre}</option>)}
              </select>
            </div>
          )}
          <div className="campo">
            <label htmlFor="pv_agrupar">Agrupar por</label>
            <select id="pv_agrupar" value={f.agrupar} onChange={(e) => cambiar("agrupar", e.target.value as FiltrosVenta["agrupar"])}>
              <option value="Familia">Familia</option>
              <option value="Ninguna">Sin agrupar</option>
            </select>
          </div>
          <div className="campo">
            <label htmlFor="pv_orden">Ordenar por</label>
            <select id="pv_orden" value={f.orden} onChange={(e) => cambiar("orden", e.target.value as OrdenVenta)}>
              {ORDENES_VENTA.filter((o) => o.valor !== "Variacion" || f.comparar).map((o) => <option key={o.valor} value={o.valor}>{o.nombre}</option>)}
            </select>
          </div>
        </div>
        <div className="clase-listado segunda-fila">
          <div className="campo campo-busqueda">
            <input id="pv_texto" type="search" aria-label="Buscar" placeholder="Buscar" value={f.texto} onChange={(e) => cambiar("texto", e.target.value)} />
          </div>
          <div className="opciones-riesgo">
            <label className="casilla"><input type="checkbox" checked={f.variantes} onChange={(e) => cambiar("variantes", e.target.checked)} />Cada variante en su línea</label>
            <label className="casilla"><input type="checkbox" checked={impreso.codigoBarras} onChange={(e) => setImpreso((o) => ({ ...o, codigoBarras: e.target.checked }))} />Imprimir el código de barras</label>
            <label className="casilla"><input type="checkbox" checked={impreso.soloNeto} onChange={(e) => setImpreso((o) => ({ ...o, soloNeto: e.target.checked }))} />Imprimir solo el precio final</label>
          </div>
        </div>
        <div className="opciones-riesgo">
          <div className="segmentado situaciones-precio" role="group" aria-label="Situación">
            {situaciones.map((s) => (
              <button key={s.valor} type="button" className={f.situacion === s.valor ? "activo" : ""} aria-pressed={f.situacion === s.valor} onClick={() => cambiar("situacion", s.valor)}>
                {s.nombre}{datos && <> <span className="cuenta">{datos.resumen[s.cuenta]}</span></>}
              </button>
            ))}
          </div>
          {hayFiltrosVenta(f) && (
            <button type="button" className="btn small ghost" onClick={() => setF((x) => ({ ...filtrosVentaIniciales(x.de, x.id), agrupar: x.agrupar, orden: x.orden === "Variacion" ? "Articulo" : x.orden, variantes: x.variantes }))}>Quitar filtros</button>
          )}
        </div>
      </section>

      {mensaje && <p className="aviso" role="status">{mensaje}</p>}
      {error && <p className="aviso error" role="alert">{error}</p>}
      {falta && <p className="vacio-ficha">{f.de === "Cliente" ? "Elige el cliente." : "Elige el tipo de cliente."}</p>}
      {!falta && !datos && !error && <p className="vacio-ficha">Cargando…</p>}
      {datos && (
        <section className="tarjeta-lista tarjeta-seccion">
          {cuantos === 0 ? <p className="vacio-ficha">Ningún precio cumple los filtros.</p> : <Tabla datos={datos} onAbrir={(p) => navegar(`/productos/${p.productoId}?pestana=precios`)} />}
        </section>
      )}
      {catalogo && datos && (
        <CatalogoArticulos consulta={consulta} archivo={`catalogo-${nombreLimpio()}-${datos.dia.replace(/-/g, "")}.pdf`} emails={susEmails} envia={exporta} agrupado={datos.agrupacion !== "Ninguna"}
          onCerrar={() => setCatalogo(false)}
          onEnviado={(email) => {
            setCatalogo(false);
            setMensaje(`Catálogo enviado a ${email}.`);
          }} />
      )}
      {emails && datos && (
        <EnviarCorreo titulo="Enviar la lista de precios" asunto={datos.de === "Tarifa" ? `Tarifa de precios: ${datos.nombre}` : "Tarifa de precios"} emails={emails}
          cuerpo={`Te enviamos nuestra tarifa de precios del ${fecha(datos.dia)}.`} onCerrar={() => setEmails(null)}
          onEnviar={async (correo) => {
            await api.post(`/informes/precios-venta/correo${consultaVenta(f, impreso)}`, correo);
            setEmails(null);
            setMensaje(`Enviada a ${correo.email}.`);
          }} />
      )}
    </div>
  );
}

function Tabla({ datos, onAbrir }: { datos: ListaPrecios; onAbrir: (p: PrecioLista) => void }) {
  const precios = datos.grupos.flatMap((g) => g.precios);
  const conFin = precios.some((p) => p.hasta);
  const columnas = 5 + (datos.comparar ? 1 : 0) + (conFin ? 1 : 0);
  return (
    <div className="tabla-desplazable">
      <table className="tabla-ficha tabla-clic tabla-riesgo tabla-precios" aria-label="Precios de venta">
        <thead>
          <tr>
            <th>Artículo</th>
            <th className="num">Precio</th>
            <th className="num">Queda</th>
            <th className="num">IVA</th>
            {datos.comparar && <th className="num">Respecto al {fecha(datos.comparar)}</th>}
            {conFin && <th>Oferta hasta</th>}
            <th>De dónde sale</th>
          </tr>
        </thead>
        {datos.grupos.map((g) => (
          <tbody key={g.clave} aria-label={datos.agrupacion === "Ninguna" ? undefined : g.nombre}>
            {datos.agrupacion !== "Ninguna" && (
              <tr className="fila-grupo"><th colSpan={columnas} scope="rowgroup">{g.nombre} <span className="cuenta-grupo">{cuantosPrecios(g.precios.length)}</span></th></tr>
            )}
            {g.precios.map((p) => <Fila key={p.productoId} p={p} datos={datos} conFin={conFin} onAbrir={() => onAbrir(p)} />)}
          </tbody>
        ))}
      </table>
    </div>
  );
}

function Fila({ p, datos, conFin, onAbrir }: { p: PrecioLista; datos: ListaPrecios; conFin: boolean; onAbrir: () => void }) {
  const escalado = p.tramos.length > 1 || (p.tramos[0]?.cantidadDesde ?? 0) > 0;
  return (
    <tr onClick={onAbrir}>
      <td className="texto">
        <button type="button" className="enlace" onClick={(e) => { e.stopPropagation(); onAbrir(); }} aria-label={`Abrir los precios de ${p.articulo}`}>{p.articulo}</button>
        {p.variantes > 0 && <span className="pill">{p.variantes === 1 ? "1 variante" : `${p.variantes} variantes`}</span>}
        {p.referencia && <span className="detalle-cliente mono">{p.referencia}</span>}
        {p.delCliente && <span className="detalle-cliente">Su ref. {p.delCliente.codigo}{p.delCliente.nombre && ` · ${p.delCliente.nombre}`}</span>}
      </td>
      <td className="num" data-titulo="Precio">
        {p.tramos.length === 0 ? <span className="mal">{p.faltaCambio ? `Sin cambio de ${p.faltaCambio}` : "Sin precio"}</span> : p.tramos.map((t, i) => (
          <span key={t.cantidadDesde} className="linea-tramo">
            {escalado && <span className="desde-tramo">{t.cantidadDesde > 0 ? `${cantidadCon(t.cantidadDesde, p.unidad)} o más` : `Menos de ${cantidadCon(p.tramos[i + 1]?.cantidadDesde ?? 0, p.unidad)}`}</span>}
            <span>{enDivisa(t.precio, datos.divisa)}</span>
          </span>
        ))}
        {p.tramos.length > 0 && <span className="detalle-cliente">por {porUnidad(p.precioPor, p.unidad)}</span>}
      </td>
      <td className="num" data-titulo="Queda">
        {p.tramos.map((t) => (
          <span key={t.cantidadDesde} className="linea-tramo">
            {t.descuento !== 0 && <span className="desde-tramo">−{t.descuento.toLocaleString("es-ES")} %</span>}
            <strong>{enDivisa(t.neto, datos.divisa)}</strong>
          </span>
        ))}
      </td>
      <td className="num" data-titulo="IVA">{p.porcentajeIva.toLocaleString("es-ES")} %</td>
      {datos.comparar && (
        <td className="num" data-titulo={`Respecto al ${fecha(datos.comparar)}`}>
          {p.variacion === null ? "—" : porcentaje(p.variacion)}
          {p.anterior !== null && p.variacion !== 0 && <span className="detalle-cliente">antes {enDivisa(p.anterior, datos.divisa)}</span>}
        </td>
      )}
      {conFin && <td data-titulo="Oferta hasta">{p.hasta ? fecha(p.hasta) : ""}</td>}
      <td className="origen-precio" data-titulo="De dónde sale">{deDondeSale(p) || "—"}</td>
    </tr>
  );
}
