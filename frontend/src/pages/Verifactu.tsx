import { useCallback, useEffect, useMemo, useState } from "react";
import { Cifra } from "../components/Cifra";
import { ConfiguracionVerifactu } from "../components/ConfiguracionVerifactu";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { SistemaVerifactu } from "../components/SistemaVerifactu";
import { api } from "../lib/cliente";
import { consultaDe } from "../lib/documentosAlmacen";
import { fecha, fechaHora } from "../lib/format";
import { descargarListado } from "../lib/listadoTerceros";
import { RutaFicha, useAnotarConsulta, useConsulta, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import {
  cuantosRegistros, estadoEnvio, estadoRemision, euros, mensajeRemision, nombreEntorno, nombreRegistro, SITUACIONES_REGISTRO,
  type EnvioVerifactu, type RegistroVerifactu, type ResultadoRemision, type SituacionVerifactu,
} from "../lib/verifactu";
import { FichaRegistroVerifactu } from "./FichaRegistroVerifactu";

const VISTAS = [{ id: "registros", nombre: "Registros" }, { id: "envios", nombre: "Envíos" }, { id: "configuracion", nombre: "Configuración" }, { id: "sistema", nombre: "Sistema" }] as const;
type Vista = (typeof VISTAS)[number]["id"];

const vistaDe = (c: URLSearchParams): Vista => VISTAS.find((v) => v.id === c.get("vista"))?.id ?? "registros";
const filtrosDe = (c: URLSearchParams) => ({ situacion: c.get("situacion") ?? "", desde: c.get("desde") ?? "", hasta: c.get("hasta") ?? "", texto: c.get("texto") ?? "", envioId: c.get("envioId") ?? "" });

/** La remisión de los registros de facturación a la AEAT: cómo va, cada registro con su respuesta, los envíos y la configuración. Un registro se abre a página completa (/verifactu/{id}). */
export function Verifactu() {
  const toast = useToast();
  const inicial = useConsulta();
  const [vista, setVista] = useState<Vista>(() => vistaDe(inicial));
  const [situacion, setSituacion] = useState<SituacionVerifactu | null>(null);
  const [filtros, setFiltros] = useState(() => filtrosDe(inicial));
  const [registros, setRegistros] = useState<RegistroVerifactu[] | null>(null);
  const [envios, setEnvios] = useState<EnvioVerifactu[] | null>(null);
  const [hayMas, setHayMas] = useState(false);
  const [error, setError] = useState("");
  const [enviando, setEnviando] = useState(false);
  const [vuelta, setVuelta] = useState(0);
  const refrescar = useCallback(() => setVuelta((v) => v + 1), []);
  const anotada = consultaDe({ vista: vista === "registros" ? "" : vista, ...(vista === "registros" ? filtros : {}) });
  useAnotarConsulta(anotada);
  // Un enlace del aviso permanente llega con la pantalla ya abierta: se atiende lo que pide.
  const pedida = inicial.toString();
  useEffect(() => {
    if (!pedida || `?${pedida}` === anotada) return;
    const consulta = new URLSearchParams(pedida);
    setVista(vistaDe(consulta));
    setFiltros(filtrosDe(consulta));
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [pedida]);

  useEffect(() => {
    let vigente = true;
    api.get<SituacionVerifactu>("/verifactu").then((s) => { if (vigente) { setSituacion(s); setError(""); } }).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [vuelta]);
  const consulta = consultaDe(filtros);
  useEffect(() => {
    let vigente = true;
    const espera = setTimeout(() => {
      api.get<{ registros: RegistroVerifactu[]; hayMas: boolean }>(`/verifactu/registros${consulta}`)
        .then((l) => { if (vigente) { setRegistros(l?.registros ?? []); setHayMas(!!l?.hayMas); } }).catch((e: Error) => vigente && setError(e.message));
    }, filtros.texto ? 250 : 0);
    return () => { vigente = false; clearTimeout(espera); };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [consulta, vuelta]);
  useEffect(() => {
    if (vista !== "envios") return;
    let vigente = true;
    api.get<{ envios: EnvioVerifactu[] }>("/verifactu/envios").then((l) => vigente && setEnvios(l?.envios ?? [])).catch((e: Error) => vigente && setError(e.message));
    return () => { vigente = false; };
  }, [vista, vuelta]);

  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista<{ id: string }>(registros, { cargar: (id) => Promise.resolve({ id }), alFallar: (m) => toast(m, "err") });
  const poner = (cambio: Partial<typeof filtros>) => setFiltros((f) => ({ ...f, envioId: "", ...cambio }));
  async function remitir() {
    setEnviando(true);
    await api.post<ResultadoRemision>("/verifactu/envios", {}).then((r) => { const m = mensajeRemision(r); toast(m.texto, m.clase); refrescar(); }).catch((e: Error) => toast(e.message, "err"));
    setEnviando(false);
  }

  const columnas = useMemo<Columna<RegistroVerifactu>[]>(() => [
    { clave: "orden", titulo: "Orden", numerica: true, valor: (r) => r.orden, render: (r) => r.orden },
    { clave: "generado", titulo: "Generado", valor: (r) => r.generadoEn, render: (r) => fechaHora(r.generadoEn) },
    { clave: "clase", titulo: "Registro", filtro: "opciones", valor: nombreRegistro, render: nombreRegistro },
    { clave: "numero", titulo: "Factura", valor: (r) => r.numero, render: (r) => <><strong className="mono entero">{r.numero}</strong><span className="dato-menor">{r.tipoFactura ? `${r.tipoFactura} · ` : ""}{fecha(r.fecha)}</span></> },
    { clave: "cliente", titulo: "Cliente", minimo: 150, valor: (r) => r.cliente, render: (r) => r.cliente },
    { clave: "cuota", titulo: "Cuota", numerica: true, valor: (r) => r.cuota ?? 0, render: (r) => euros(r.cuota) },
    { clave: "importe", titulo: "Importe", numerica: true, valor: (r) => r.importe ?? 0, render: (r) => euros(r.importe) },
    {
      clave: "estado", titulo: "Estado", filtro: "opciones", valor: (r) => estadoRemision(r.estado).nombre,
      render: (r) => { const e = estadoRemision(r.estado); return <><span className={`pill ${e.clase}`}>{e.nombre}</span>{r.entorno === "Pruebas" && <span className="dato-menor">Pruebas</span>}</>; },
    },
    { clave: "respuesta", titulo: "Respuesta de la AEAT", minimo: 190, valor: (r) => r.descripcionError ?? "", render: (r) => r.descripcionError && <span className="dos-lineas" title={r.descripcionError}>{r.codigoError && <strong>{r.codigoError} · </strong>}{r.descripcionError}</span> },
  ], []);
  const tabla = useTabla(columnas, registros ?? []);
  const deEnvio = filtros.envioId && envios?.find((e) => e.id === filtros.envioId);

  const colEnvios = useMemo<Columna<EnvioVerifactu>[]>(() => [
    { clave: "fecha", titulo: "Envío", valor: (e) => e.iniciadoEn, render: (e) => <>{fechaHora(e.iniciadoEn)}<span className="dato-menor">{nombreEntorno(e.entorno)}{e.incidencia && " · tras incidencia"}</span></> },
    { clave: "estado", titulo: "Estado", filtro: "opciones", valor: (e) => estadoEnvio(e.estado).nombre, render: (e) => { const x = estadoEnvio(e.estado); return <span className={`pill ${x.clase}`}>{x.nombre}</span>; } },
    { clave: "registros", titulo: "Registros", numerica: true, valor: (e) => e.registros, suma: (n) => n, render: (e) => <button type="button" className="enlace" aria-label={`Ver ${cuantosRegistros(e.registros)}`} onClick={() => { setFiltros({ ...filtrosDe(new URLSearchParams()), envioId: e.id }); setVista("registros"); }}>{e.registros}</button> },
    { clave: "aceptados", titulo: "Aceptados", numerica: true, valor: (e) => e.aceptados, suma: (n) => n, render: (e) => e.aceptados || "" },
    { clave: "errores", titulo: "Con errores", numerica: true, valor: (e) => e.conErrores, suma: (n) => n, render: (e) => e.conErrores || "" },
    { clave: "rechazados", titulo: "Rechazados", numerica: true, valor: (e) => e.rechazados, suma: (n) => n, render: (e) => (e.rechazados ? <strong className="mal">{e.rechazados}</strong> : "") },
    { clave: "csv", titulo: "CSV", valor: (e) => e.csv ?? "", render: (e) => e.csv && <span className="mono entero">{e.csv}</span> },
    { clave: "mensaje", titulo: "Mensaje", minimo: 200, valor: (e) => e.mensaje ?? "", render: (e) => e.mensaje && <span className="dos-lineas" title={e.mensaje}>{e.codigo && <strong>{e.codigo} · </strong>}{e.mensaje}</span> },
    {
      clave: "acciones", titulo: "", render: (e) => (e.estado !== "EnCurso" && e.estado !== "SinRespuesta"
        ? <button type="button" className="btn small terciario" onClick={() => void descargarListado(`/verifactu/envios/${e.id}/respuesta`, `respuesta-aeat-${e.id.slice(0, 8)}.xml`).catch((x: Error) => toast(x.message, "err"))}>Respuesta</button> : ""),
    },
  ], [toast]);

  const s = situacion;
  const porCorregir = s ? s.rechazados + s.conErrores : 0;
  return (
    <>
      <RutaFicha base="/verifactu" {...ruta} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}><FichaRegistroVerifactu key={ficha.registro.id + vuelta} id={ficha.registro.id} onCerrar={cerrar} onCambio={refrescar} onAbrir={(id) => abrir({ id })} /></FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>VERI*FACTU</h1>
            {s && sesion.tienePermiso("factura.emitir") && (s.modalidad === "Verifactu" || s.pendientes > 0) && (
              <div className="acciones-lista"><button type="button" className="btn" disabled={enviando || s.pendientes === 0} onClick={() => void remitir()}>{enviando ? "Remitiendo…" : "Remitir ahora"}</button></div>
            )}
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {s?.incidencia && <p className="aviso error" role="alert">Remisión detenida desde el {fechaHora(s.incidenciaDesde)}. {s.incidencia}{s.proximoEnvio && ` Próximo intento: ${fechaHora(s.proximoEnvio)}.`}</p>}
          {s && (
            <div className="cifras-riesgo cifras-informe" aria-label="Situación de la remisión">
              <Cifra titulo="Modalidad" valor={s.modalidad === "Verifactu" ? "VERI*FACTU" : s.modalidad === "Sii" ? "SII" : "Sin remisión"} detalle={s.modalidad === "Verifactu" ? `Entorno: ${nombreEntorno(s.entorno).toLowerCase()}` : null} />
              <Cifra titulo="Pendientes" valor={String(s.pendientes)} detalle={s.primeroPendiente && `Desde el ${fechaHora(s.primeroPendiente)}`} tono={s.incidencia && s.pendientes > 0 ? "neg" : undefined} />
              <Cifra titulo="Por corregir" valor={String(porCorregir)} detalle={porCorregir ? [s.rechazados && `${s.rechazados} ${s.rechazados === 1 ? "rechazado" : "rechazados"}`, s.conErrores && `${s.conErrores} con errores`].filter(Boolean).join(" · ") : null} tono={porCorregir ? "neg" : undefined} />
              <Cifra titulo="Último envío" valor={s.ultimoEnvio ? fecha(s.ultimoEnvio) : "—"} detalle={s.ultimoEnvio && fechaHora(s.ultimoEnvio).slice(11)} />
              <Cifra titulo="Certificado" valor={!s.certificado ? "Sin certificado" : s.certificado.caducado ? "Caducado" : fecha(s.certificado.hasta)} detalle={s.certificado?.titular} tono={(!s.certificado && s.modalidad === "Verifactu") || s.certificado?.caducado ? "neg" : s.certificado?.porCaducar ? "warn" : undefined} />
            </div>
          )}
          <div className="acciones-lista filtros-lista">
            <div className="segmentado" role="group" aria-label="Vista">
              {VISTAS.map((v) => <button key={v.id} type="button" className={v.id === vista ? "activo" : ""} aria-pressed={v.id === vista} onClick={() => setVista(v.id)}>{v.nombre}</button>)}
            </div>
            {vista === "registros" && (
              <>
                <input type="search" className="buscador" placeholder="Buscar" aria-label="Buscar registros" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
                <select aria-label="Situación" value={filtros.situacion} onChange={(e) => poner({ situacion: e.target.value })}>{SITUACIONES_REGISTRO.map((x) => <option key={x.valor} value={x.valor}>{x.nombre}</option>)}</select>
                <label className="entre-fechas">Desde <input type="date" value={filtros.desde} onChange={(e) => poner({ desde: e.target.value })} /></label>
                <label className="entre-fechas">Hasta <input type="date" value={filtros.hasta} onChange={(e) => poner({ hasta: e.target.value })} /></label>
                {filtros.envioId && <button type="button" className="btn small secondary" onClick={() => poner({})}>{deEnvio ? `Envío del ${fechaHora(deEnvio.iniciadoEn)}` : "Un envío"} ✕</button>}
              </>
            )}
          </div>
          {vista === "registros" && (registros === null ? !error && <p className="muted">Cargando…</p> : (
            <>
              {hayMas && <p className="aviso" role="note">Se muestran los {cuantosRegistros(registros.length)} más recientes: acota la búsqueda.</p>}
              <div className="tarjeta-lista">
                <DataTable tabla={tabla} nombres={["registro", "registros"]} exportarComo="registros-facturacion" claveFila={(r) => r.id} onFila={(r) => abrir(r)} vacio={consulta ? "Sin resultados." : "Sin registros de facturación."} />
              </div>
            </>
          ))}
          {vista === "envios" && (envios === null ? !error && <p className="muted">Cargando…</p> : (
            <div className="tarjeta-lista"><DataTable columnas={colEnvios} filas={envios} nombres={["envío", "envíos"]} exportarComo="envios-verifactu" claveFila={(e) => e.id} vacio="Sin envíos." /></div>
          ))}
          {vista === "configuracion" && s && <ConfiguracionVerifactu situacion={s} onCambio={(n) => { setSituacion(n); refrescar(); }} />}
          {vista === "sistema" && s && <SistemaVerifactu sistema={s.sistema} />}
        </div>
      )}
    </>
  );
}
