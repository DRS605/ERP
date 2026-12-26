import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { Confirmacion } from "../components/BajaTercero";
import { DisenoAnalisis } from "../components/DisenoAnalisis";
import { Campo } from "../components/Ficha";
import { FiltroAnalisis } from "../components/FiltroAnalisis";
import { GraficoAnalisis } from "../components/GraficoAnalisis";
import { Modal } from "../components/Modal";
import { RegistrosAnalisis } from "../components/RegistrosAnalisis";
import { CLASE_PILL, TablaAnalisis } from "../components/TablaAnalisis";
import {
  coherente, COMPARACIONES, conSigno, consultaPara, datosGrafico, disenoDe, disenoNuevo, escribir, fechasDe, filtrando, filtroEscrito, filtrosDeFila, igualDiseno, leerDiseno, periodoEscrito, PERIODOS, variacion,
  type Catalogo, type Comparacion, type Datos, type Diseno, type Filtro, type Guardado, type OrdenSobre, type Periodo, type Resultado, type Valor,
} from "../lib/analisis";
import { api } from "../lib/cliente";
import { hoyIso } from "../lib/hoy";
import { descargarListado } from "../lib/listadoTerceros";
import { useAnotarConsulta, useConsulta, useIr } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";

/** De dónde son los datos y con qué clave se guardan sus informes: la misma pantalla sirve para otros módulos. */
interface Area { area: string; titulo: string; ruta: string }

/** Un informe abierto: el diseño que se ve y el que tenía al abrirlo. */
interface Abierto {
  clase: "predefinido" | "guardado" | "nuevo";
  /** La clave del predefinido o el identificador del guardado. */
  id: string;
  nombre: string;
  diseno: Diseno;
  original: Diseno;
}

/** Lo que cambia de un diseño a otro, para que la dirección no lleve todo. */
const cambiosDe = (d: Diseno, original: Diseno): Partial<Diseno> =>
  Object.fromEntries(Object.entries(d).filter(([clave, valor]) => JSON.stringify(valor) !== JSON.stringify(original[clave as keyof Diseno])));

/** El informe que pide la dirección: ?informe=ventas-cliente, ?vista={id} o ninguno, con lo que se haya cambiado (&diseno=…). */
function informeDe(consulta: URLSearchParams, catalogo: Catalogo, guardados: Guardado[]): Abierto | null {
  const cambios = consulta.get("diseno");
  const con = (a: Omit<Abierto, "diseno">): Abierto => {
    if (!cambios) return { ...a, diseno: a.original };
    try {
      return { ...a, diseno: leerDiseno(JSON.stringify({ ...a.original, ...(JSON.parse(cambios) as Partial<Diseno>) }), catalogo.datos) ?? a.original };
    } catch {
      return { ...a, diseno: a.original };
    }
  };
  const predefinido = catalogo.informes.find((x) => x.clave === consulta.get("informe"));
  if (predefinido) return con({ clase: "predefinido", id: predefinido.clave, nombre: predefinido.nombre, original: disenoDe(predefinido) });
  const guardado = guardados.find((x) => x.id === consulta.get("vista"));
  const suyo = guardado && leerDiseno(guardado.configuracionJson, catalogo.datos);
  if (guardado && suyo) return con({ clase: "guardado", id: guardado.id, nombre: guardado.nombre, original: suyo });
  return cambios ? con({ clase: "nuevo", id: "", nombre: "Informe nuevo", original: disenoNuevo(catalogo.datos[0]) }) : null;
}

function direccionDe(a: Abierto | null): string {
  if (!a) return "";
  const q = new URLSearchParams();
  if (a.clase === "predefinido") q.set("informe", a.id);
  if (a.clase === "guardado") q.set("vista", a.id);
  if (a.clase === "nuevo" || !igualDiseno(a.diseno, a.original)) q.set("diseno", JSON.stringify(cambiosDe(a.diseno, a.original)));
  return q.toString();
}

/** Los informes de análisis de un área: los predefinidos, los guardados por el usuario y los compartidos con la empresa. */
export function PaginaAnalisis({ area, titulo, ruta }: Area) {
  const toast = useToast();
  const ir = useIr();
  const consulta = useConsulta();
  const pedida = consulta.toString();
  const [catalogo, setCatalogo] = useState<Catalogo | null>(null);
  const [guardados, setGuardados] = useState<Guardado[]>([]);
  const [abierto, setAbierto] = useState<Abierto | null>(null);
  const [listo, setListo] = useState(false);
  const [error, setError] = useState("");
  const pantalla = `analisis-${area}`;

  const leerGuardados = useCallback(() => api.get<Guardado[]>(`/informes/vistas?pantalla=${pantalla}`).then((v) => { setGuardados(v ?? []); return v ?? []; }), [pantalla]);
  useEffect(() => {
    let vivo = true;
    Promise.all([api.get<Catalogo>(`/informes/analisis/catalogo?area=${area}`), leerGuardados().catch(() => [])])
      .then(([c]) => { if (vivo) setCatalogo(c); })
      .catch((e: Error) => { if (vivo) setError(e.message); });
    return () => { vivo = false; };
  }, [area, leerGuardados]);

  // La dirección manda cuando la cambia otro (el menú, atrás); lo que se cambia aquí se anota en ella.
  const anotada = direccionDe(abierto);
  const escrita = useRef("");
  if (listo) escrita.current = anotada;
  useEffect(() => {
    if (!catalogo || (listo && pedida === escrita.current)) return;
    setAbierto(informeDe(new URLSearchParams(pedida), catalogo, guardados));
    setListo(true);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [catalogo, pedida]);
  const direccion = listo ? anotada : pedida;
  useAnotarConsulta(direccion && `?${direccion}`);

  const abrir = (a: Abierto | null) => { setAbierto(a); ir?.(`${ruta}${a ? `?${direccionDe(a)}` : ""}`); };
  const eliminar = async (g: Guardado) => { await api.del(`/informes/vistas/${g.id}`); await leerGuardados(); toast("Informe eliminado"); };
  const guardar = async (nombre: string, compartir: boolean) => {
    const v = await api.post<Guardado>("/informes/vistas", { pantalla, nombre, configuracion: JSON.stringify(abierto!.diseno), compartir, predeterminada: false });
    await leerGuardados();
    toast("Informe guardado");
    if (v) abrir({ clase: "guardado", id: v.id, nombre: v.nombre, diseno: abierto!.diseno, original: abierto!.diseno });
  };
  const actualizar = async (id: string, nombre: string, diseno: Diseno) => {
    await api.put(`/informes/vistas/${id}`, { nombre, configuracion: JSON.stringify(diseno), predeterminada: false });
    await leerGuardados();
    toast("Informe guardado");
    setAbierto((a) => (a?.id === id ? { ...a, nombre, original: diseno } : a));
  };

  if (error) return <><div className="cabecera-lista"><h1>{titulo}</h1></div><p className="aviso error" role="alert">{error}</p></>;
  if (!catalogo || !listo) return <><div className="cabecera-lista"><h1>{titulo}</h1></div><p className="muted" role="status">Cargando…</p></>;
  if (!abierto) return <ListaInformes {...{ titulo, catalogo, guardados, onEliminar: eliminar, onRenombrar: actualizar }} onAbrir={(q) => abrir(informeDe(new URLSearchParams(q), catalogo, guardados))} />;
  const guardado = guardados.find((g) => g.id === abierto.id);
  return (
    <InformeAnalisis
      key={`${abierto.clase}|${abierto.id}`} catalogo={catalogo} abierto={abierto} titulo={titulo} onVolver={() => abrir(null)}
      onCambio={(diseno) => setAbierto((a) => a && { ...a, diseno })} onGuardarComo={guardar}
      onGuardar={guardado && puedeCambiar(guardado) ? () => actualizar(guardado.id, guardado.nombre, abierto.diseno) : undefined}
    />
  );
}

export const AnalisisVentas = () => <PaginaAnalisis area="ventas" titulo="Análisis de ventas" ruta="/analisis-ventas" />;

export const AnalisisCompras = () => <PaginaAnalisis area="compras" titulo="Análisis de compras" ruta="/analisis-compras" />;

const puedeCompartir = () => sesion.tienePermiso("empresa.ajustes");
const puedeCambiar = (g: Guardado) => g.mia || (g.compartida && puedeCompartir());

// ------------------------------------------------------------------------------------------------ La lista

interface PropsLista {
  titulo: string;
  catalogo: Catalogo;
  guardados: Guardado[];
  /** Con la consulta de la dirección del informe. */
  onAbrir: (consulta: string) => void;
  onEliminar: (g: Guardado) => Promise<void>;
  onRenombrar: (id: string, nombre: string, diseno: Diseno) => Promise<void>;
}

function ListaInformes({ titulo, catalogo, guardados, onAbrir, onEliminar, onRenombrar }: PropsLista) {
  const [busca, setBusca] = useState("");
  const [borrar, setBorrar] = useState<Guardado | null>(null);
  const [renombrar, setRenombrar] = useState<Guardado | null>(null);
  const [nombre, setNombre] = useState("");
  const plano = (t: string) => t.normalize("NFD").replace(/[\u0300-\u036f]/g, "").toLowerCase();
  const sale = (x: { nombre: string }) => plano(x.nombre).includes(plano(busca.trim()));
  const suyos = guardados.filter(sale);
  const grupos = catalogo.datos.map((d) => ({ datos: d, informes: catalogo.informes.filter((x) => x.consulta.datos === d.clave && sale(x)) })).filter((g) => g.informes.length > 0);

  return (
    <div className="pagina-analisis">
      <div className="cabecera-lista">
        <h1>{titulo}</h1>
        <div className="acciones-lista">
          <input className="buscador" type="search" aria-label="Buscar informes" placeholder="Buscar" value={busca} onChange={(e) => setBusca(e.target.value)} />
          <button type="button" className="btn" onClick={() => onAbrir("diseno={}")}>Informe nuevo</button>
        </div>
      </div>
      <div className="lista-informes">
        {suyos.length > 0 && (
          <section className="tarjeta-lista" aria-label="Informes guardados">
            <h2>Informes guardados</h2>
            <ul>
              {suyos.map((g) => (
                <li key={g.id}>
                  <button type="button" className="abre-informe" onClick={() => onAbrir(`vista=${g.id}`)}>{g.nombre}</button>
                  {g.compartida && <span className="pill info">Compartido</span>}
                  {puedeCambiar(g) && (
                    <span className="acciones-informe">
                      <button type="button" className="btn small terciario" aria-label={`Cambiar nombre de ${g.nombre}`} onClick={() => { setNombre(g.nombre); setRenombrar(g); }}>Cambiar nombre</button>
                      <button type="button" className="btn small terciario peligro" aria-label={`Eliminar ${g.nombre}`} onClick={() => setBorrar(g)}>Eliminar</button>
                    </span>
                  )}
                </li>
              ))}
            </ul>
          </section>
        )}
        {grupos.map(({ datos, informes }) => (
          <section key={datos.clave} className="tarjeta-lista" aria-label={datos.nombre}>
            <h2>{datos.nombre}</h2>
            <ul>{informes.map((x) => <li key={x.clave}><button type="button" className="abre-informe" onClick={() => onAbrir(`informe=${x.clave}`)}>{x.nombre}</button></li>)}</ul>
          </section>
        ))}
        {suyos.length === 0 && grupos.length === 0 && <p className="vacio-ficha">Sin resultados.</p>}
      </div>
      {borrar && (
        <Confirmacion titulo="Eliminar informe" textoAceptar="Eliminar" peligro onCancelar={() => setBorrar(null)} onAceptar={async () => { await onEliminar(borrar); setBorrar(null); }}>
          <p>Se eliminará «{borrar.nombre}»{borrar.compartida ? " para todos los usuarios de la empresa" : ""}.</p>
        </Confirmacion>
      )}
      {renombrar && (
        <Modal titulo="Cambiar nombre" onCerrar={() => setRenombrar(null)} conEscape
          onGuardar={async () => {
            if (!nombre.trim()) throw new Error("Indica el nombre.");
            await onRenombrar(renombrar.id, nombre.trim(), JSON.parse(renombrar.configuracionJson) as Diseno);
            setRenombrar(null);
          }}>
          <Campo etiqueta="Nombre" id="an_nombre"><input id="an_nombre" maxLength={80} value={nombre} onChange={(e) => setNombre(e.target.value)} /></Campo>
        </Modal>
      )}
    </div>
  );
}

// ------------------------------------------------------------------------------------------------ Un informe

interface PropsInforme {
  catalogo: Catalogo;
  abierto: Abierto;
  titulo: string;
  onVolver: () => void;
  onCambio: (diseno: Diseno) => void;
  onGuardarComo: (nombre: string, compartir: boolean) => Promise<void>;
  /** Solo si es un informe guardado que se puede cambiar. */
  onGuardar?: () => Promise<void>;
}

function InformeAnalisis({ catalogo, abierto, titulo, onVolver, onCambio, onGuardarComo, onGuardar }: PropsInforme) {
  const toast = useToast();
  const d = abierto.diseno;
  const datos = catalogo.datos.find((x) => x.clave === d.datos)!;
  const [resultado, setResultado] = useState<Resultado | null>(null);
  const [error, setError] = useState("");
  const [cargando, setCargando] = useState(true);
  const [disenando, setDisenando] = useState(abierto.clase === "nuevo");
  const [medida, setMedida] = useState("");
  const [filtro, setFiltro] = useState<number | "nuevo" | null>(null);
  const [registros, setRegistros] = useState<{ titulo: string; filtros: Filtro[] } | null>(null);
  const [guardando, setGuardando] = useState<{ nombre: string; compartir: boolean } | null>(null);
  // Cómo se llaman los valores de los filtros, que se guardan por su clave.
  const [nombres, setNombres] = useState<Record<string, Valor>>({});
  const recordar = useCallback((dimension: string, valores: Valor[]) => setNombres((antes) => ({ ...antes, ...Object.fromEntries(valores.map((v) => [`${dimension}|${v.clave ?? ""}`, v])) })), []);

  const fecha = datos.fechas.find((f) => f.clave === d.fecha) ?? datos.fechas[0];
  const peticion = useMemo(() => consultaPara(d, datos), [d, datos]);
  const pedida = JSON.stringify(peticion);
  const modificado = !igualDiseno(d, abierto.original);
  const turno = useRef(0);
  const primera = useRef(true);
  useEffect(() => {
    const numero = ++turno.current;
    setCargando(true);
    const espera = setTimeout(() => {
      api.post<Resultado>("/informes/analisis/consulta", JSON.parse(pedida))
        .then((r) => { if (numero !== turno.current || !r) return; setResultado(r); setError(""); r.filtros.forEach((f) => recordar(f.dimension, f.valores)); })
        .catch((e: Error) => { if (numero === turno.current) setError(e.message); })
        .finally(() => { if (numero === turno.current) setCargando(false); });
    }, primera.current ? 0 : 250);
    primera.current = false;
    return () => clearTimeout(espera);
  }, [pedida, recordar]);

  const poner = (cambio: Partial<Diseno>) => onCambio(coherente({ ...d, ...cambio }));
  const cambiarPeriodo = (periodo: Periodo) => {
    // Al personalizarlo se parte de las fechas que se están viendo.
    const { desde, hasta } = fechasDe(d, fecha.prevista);
    poner(periodo === "fechas" ? { periodo, desde: desde ?? "", hasta: hasta ?? "" } : { periodo });
  };
  const ponerFiltro = (cambiado: Filtro) => { poner({ filtros: filtro === "nuevo" ? [...d.filtros, cambiado] : d.filtros.map((f, i) => (i === filtro ? cambiado : f)) }); setFiltro(null); };
  const ordenar = (clave: string, sobre: OrdenSobre = "Actual") => {
    const esDimension = d.filas.includes(clave);
    const mismo = d.orden === clave && (esDimension || d.ordenSobre === sobre);
    poner({ orden: clave, ordenSobre: sobre, ascendente: mismo ? !d.ascendente : esDimension });
  };
  const descargar = (formato: "pdf" | "excel" | "csv") =>
    descargarListado(`/informes/analisis/${formato}`, `${abierto.nombre.toLowerCase().normalize("NFD").replace(/[^a-z0-9]+/g, "-").replace(/^-+|-+$/g, "")}-${hoyIso().replace(/-/g, "")}.${formato === "excel" ? "xlsx" : formato}`, { consulta: peticion, titulo: abierto.clase === "nuevo" ? null : abierto.nombre })
      .catch((e: Error) => toast(e.message, "err"));

  const valorDe = (dimension: string, clave: string): Valor => nombres[`${dimension}|${clave}`] ?? { clave, codigo: null, nombre: clave.length === 36 ? "…" : clave };
  const conValores = (f: Filtro) => f.valores.map((v) => (f.operador === "Contiene" ? { clave: v, codigo: null, nombre: v } : valorDe(f.dimension, v)));
  const vacio = !!resultado && resultado.filas.length <= 1 && resultado.dimensiones.length > 0;
  // El resultado que se ve puede ser aún el del diseño anterior.
  const elegida = Math.max(0, resultado?.medidas.findIndex((m) => m.clave === medida) ?? 0);
  const grafico = resultado && d.grafico && !vacio ? datosGrafico(resultado, elegida, d.ordenSobre === "Diferencia") : null;
  const exporta = sesion.tienePermiso("datos.exportar");

  return (
    <div className="pagina-analisis">
      <div className="cabecera-lista">
        <div className="titulo-analisis">
          <button type="button" className="btn small terciario" aria-label={`Volver a ${titulo}`} onClick={onVolver}>← {titulo}</button>
          <h1>{abierto.nombre}</h1>
          {modificado && abierto.clase !== "nuevo" && <span className="pill">Modificado</span>}
        </div>
        <div className="acciones-lista">
          {modificado && abierto.clase !== "nuevo" && <button type="button" className="btn small terciario" onClick={() => onCambio(abierto.original)}>Restablecer</button>}
          {exporta && <button type="button" className="btn small terciario" disabled={!resultado || vacio} onClick={() => void descargar("excel")}>Excel</button>}
          {exporta && <button type="button" className="btn small terciario" disabled={!resultado || vacio} onClick={() => void descargar("csv")}>CSV</button>}
          <button type="button" className="btn small secondary" disabled={!resultado || vacio} onClick={() => void descargar("pdf")}>Imprimir</button>
          <button type="button" className="btn small secondary" aria-pressed={disenando} onClick={() => setDisenando(!disenando)}>Diseño</button>
          <button type="button" className="btn small secondary" onClick={() => setGuardando({ nombre: abierto.clase === "nuevo" ? "" : abierto.nombre, compartir: false })}>Guardar como</button>
          {onGuardar && <button type="button" className="btn small" disabled={!modificado} onClick={() => void onGuardar().catch((e: Error) => toast(e.message, "err"))}>Guardar</button>}
        </div>
      </div>

      <section className="tarjeta-lista mando-analisis" aria-label="Filtros">
        <div className="campo">
          <label htmlFor="an_periodo">Periodo</label>
          <select id="an_periodo" value={d.periodo} onChange={(e) => cambiarPeriodo(e.target.value as Periodo)}>{PERIODOS.filter((p) => !p.prevista || fecha.prevista || p.valor === d.periodo).map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}</select>
        </div>
        {d.periodo === "fechas" && (
          <>
            <div className="campo"><label htmlFor="an_desde">Desde</label><input id="an_desde" type="date" value={d.desde} max={d.hasta || undefined} onChange={(e) => poner({ desde: e.target.value })} /></div>
            <div className="campo"><label htmlFor="an_hasta">Hasta</label><input id="an_hasta" type="date" value={d.hasta} min={d.desde || undefined} onChange={(e) => poner({ hasta: e.target.value })} /></div>
          </>
        )}
        {datos.fechas.length > 1 && (
          <div className="campo"><label htmlFor="an_fecha">Fecha</label><select id="an_fecha" value={fecha.clave} onChange={(e) => poner({ fecha: e.target.value === datos.fechas[0].clave ? "" : e.target.value })}>{datos.fechas.map((f) => <option key={f.clave} value={f.clave}>{f.nombre}</option>)}</select></div>
        )}
        <div className="campo">
          <label htmlFor="an_comparar">Comparación</label>
          <select id="an_comparar" value={d.comparar} disabled={!peticion.desde || !peticion.hasta} onChange={(e) => poner({ comparar: e.target.value as Comparacion })}>{COMPARACIONES.map((c) => <option key={c.valor} value={c.valor}>{c.nombre}</option>)}</select>
        </div>
        <ul className="filtros-puestos" aria-label="Filtros aplicados">
          {d.filtros.map((f, i) => {
            const texto = filtroEscrito({ nombre: datos.dimensiones.find((x) => x.clave === f.dimension)?.nombre ?? f.dimension, operador: f.operador, valores: conValores(f) });
            return <li key={`${i}|${texto}`} className="elegido-varios"><button type="button" className="abre-filtro" onClick={() => setFiltro(i)}>{texto}</button><button type="button" aria-label={`Quitar filtro ${texto}`} onClick={() => poner({ filtros: d.filtros.filter((_, n) => n !== i) })}>✕</button></li>;
          })}
          <li><button type="button" className="btn small secondary" onClick={() => setFiltro("nuevo")}>Añadir filtro</button></li>
        </ul>
      </section>

      <div className={disenando ? "cuerpo-analisis con-diseno" : "cuerpo-analisis"}>
        <div className={cargando && resultado ? "resultado-analisis anterior" : "resultado-analisis"} aria-busy={cargando}>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {!resultado && !error && <p className="muted" role="status">Cargando…</p>}
          {resultado && !error && (
            <>
              <p className="criterio-analisis">
                <span>{resultado.fecha.nombre}: {periodoEscrito(resultado.desde, resultado.hasta)}</span>
                {resultado.desdeAnterior && <span>{COMPARACIONES.find((c) => c.valor === d.comparar)?.nombre ?? "Anterior"}: {periodoEscrito(resultado.desdeAnterior, resultado.hastaAnterior)}</span>}
                <span>Importes en euros</span>
              </p>
              <Cifras r={resultado} elegida={elegida} onElegir={grafico ? setMedida : undefined} />
              {grafico && (
                <section className="tarjeta-lista tarjeta-grafico" aria-label="Gráfico">
                  <GraficoAnalisis datos={grafico} medida={resultado.medidas[elegida]} periodos={{ actual: periodoEscrito(resultado.desde, resultado.hasta), anterior: periodoEscrito(resultado.desdeAnterior, resultado.hastaAnterior) }} />
                </section>
              )}
              <section className="tarjeta-lista tarjeta-seccion">
                {vacio ? <p className="vacio-ficha">Sin registros en el periodo.</p> : (
                  <TablaAnalisis key={d.filas.join()} resultado={resultado} diseno={d} dimensiones={datos.dimensiones} onOrdenar={ordenar}
                    onRegistros={(camino) => setRegistros({ titulo: camino.length ? camino.map((v) => v.nombre).join(" › ") : abierto.nombre, filtros: filtrosDeFila(camino, resultado.dimensiones) })}
                    onFiltrar={(dimension, valor, excluir) => { recordar(dimension, [valor]); onCambio(filtrando(d, dimension, valor, excluir)); }}
                    onDesglosar={(nivel, dimension) => poner({ filas: [...d.filas.slice(0, nivel), dimension, ...d.filas.slice(nivel)] })} />
                )}
                {resultado.incompleto && <p className="aviso">El informe supera el máximo de filas: el detalle es parcial y los totales son los de todos los registros.</p>}
              </section>
            </>
          )}
        </div>
        {disenando && <DisenoAnalisis diseno={d} catalogo={catalogo.datos} datos={datos} onCambio={onCambio} onCerrar={() => setDisenando(false)}
          onDatos={(clave) => onCambio(coherente({ ...disenoNuevo(catalogo.datos.find((x) => x.clave === clave) as Datos), periodo: d.periodo, desde: d.desde, hasta: d.hasta }))} />}
      </div>

      {filtro !== null && <FiltroAnalisis datos={datos} diseno={d} filtro={filtro === "nuevo" ? null : { filtro: d.filtros[filtro], valores: conValores(d.filtros[filtro]) }} onCerrar={() => setFiltro(null)}
        onAceptar={(f, valores) => { recordar(f.dimension, valores); ponerFiltro(f); }} />}
      {registros && <RegistrosAnalisis titulo={registros.titulo} diseno={d} datos={datos} filtros={registros.filtros} onCerrar={() => setRegistros(null)} />}
      {guardando && (
        <Modal titulo="Guardar informe" onCerrar={() => setGuardando(null)} conEscape
          onGuardar={async () => {
            if (!guardando.nombre.trim()) throw new Error("Indica el nombre.");
            await onGuardarComo(guardando.nombre.trim(), guardando.compartir);
            setGuardando(null);
          }}>
          <Campo etiqueta="Nombre" id="an_nombre"><input id="an_nombre" maxLength={80} value={guardando.nombre} onChange={(e) => setGuardando({ ...guardando, nombre: e.target.value })} /></Campo>
          {puedeCompartir() && <label className="casilla"><input type="checkbox" checked={guardando.compartir} onChange={(e) => setGuardando({ ...guardando, compartir: e.target.checked })} /> Compartir con toda la empresa</label>}
        </Modal>
      )}
    </div>
  );
}

/** El total de cada medida con lo que ha cambiado, que al pulsarlo es el que se dibuja; y cuántos grupos hay en cada clase. */
function Cifras({ r, elegida, onElegir }: { r: Resultado; elegida: number; onElegir?: (medida: string) => void }) {
  const total = r.filas[0];
  const primeros = r.filas.filter((f) => f.nivel === 1 && f.clase);
  const clases = ["A", "B", "C"].map((clase) => ({ clase, suyos: primeros.filter((f) => f.clase === clase) })).filter((c) => c.suyos.length > 0);
  return (
    <div className="cifras-riesgo cifras-filtro cifras-analisis">
      {r.medidas.map((m, i) => {
        const v = r.desdeAnterior ? variacion(total.medidas[i], total.anteriores?.[i], m) : null;
        const cambio = v?.porcentaje ?? (m.formato === "Porcentaje" ? v?.diferencia : null);
        const dentro = (
          <>
            <span className="cifra-titulo">{m.nombre}</span>
            <strong className={(total.medidas[i] ?? 0) < 0 ? "cifra-valor neg" : "cifra-valor"}>{escribir(total.medidas[i], m.formato) || "–"}</strong>
            {r.desdeAnterior && (
              <span className="cifra-detalle">
                {cambio != null && <span className={cambio < 0 ? "neg" : undefined}>{conSigno(m.formato === "Porcentaje" ? `${escribir(cambio, "Cantidad")} puntos` : escribir(cambio, "Porcentaje"), cambio)}</span>}
                <span>Anterior: {escribir(total.anteriores?.[i], m.formato) || "sin datos"}</span>
              </span>
            )}
          </>
        );
        return onElegir && r.medidas.length > 1
          ? <button key={m.clave} type="button" className={i === elegida ? "cifra-riesgo cifra-boton activa" : "cifra-riesgo cifra-boton"} aria-pressed={i === elegida} onClick={() => onElegir(m.clave)}>{dentro}</button>
          : <div key={m.clave} className="cifra-riesgo">{dentro}</div>;
      })}
      {clases.length > 0 && (
        <div className="cifra-riesgo cifra-clases">
          <span className="cifra-titulo">Clasificación ABC</span>
          {clases.map(({ clase, suyos }) => (
            <span key={clase}><span className={CLASE_PILL[clase]}>{clase}</span><strong>{escribir(suyos.length, "Entero")}</strong>{suyos[0].participacion !== null && escribir(Number(suyos.reduce((s, f) => s + (f.participacion ?? 0), 0).toFixed(2)), "Porcentaje")}</span>
          ))}
        </div>
      )}
    </div>
  );
}
