import { useCallback, useEffect, useMemo, useState } from "react";
import { BloquearLotes, DesbloquearLotes } from "../components/BloquearLotes";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { EtiquetasArticulos } from "../components/EtiquetasArticulos";
import { FichaEnPagina } from "../components/Ficha";
import { MarcaFilas, marcarFilas } from "../components/MarcaFilas";
import { leerAlmacenes } from "../lib/almacenes";
import { api } from "../lib/cliente";
import { PLAZOS, rutaLotes, SIN_FILTROS, SITUACIONES, vidaQueQueda, type FichaDeLote, type FiltrosLotes, type ListaLotes, type Lote, type PlazoCaducidad } from "../lib/fichasLote";
import { eur, fecha } from "../lib/format";
import type { Almacen } from "../lib/movimientosStock";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { sesion } from "../lib/sesion";
import { useToast } from "../lib/toast";
import { cantidadCon } from "../lib/unidades";
import { FichaLote } from "./FichaLote";

type Dialogo = "bloquear" | "desbloquear" | "etiquetas";

/** Los lotes y números de serie de la empresa: qué hay de cada uno, cuándo caduca y si se puede servir. La ficha se abre a página completa (/lotes/{id}). */
export function Lotes() {
  const toast = useToast();
  const [lista, setLista] = useState<ListaLotes | null>(null);
  const [error, setError] = useState("");
  const [filtros, setFiltros] = useState<FiltrosLotes>(SIN_FILTROS);
  const [almacenes, setAlmacenes] = useState<Almacen[]>([]);
  const [elegidos, setElegidos] = useState<Set<string>>(new Set());
  const [dialogo, setDialogo] = useState<Dialogo | null>(null);
  const puede = sesion.tienePermiso("inventario.gestionar");

  const ruta = rutaLotes(filtros);
  const cargar = useCallback(() => {
    let vigente = true;
    api.get<ListaLotes>(ruta)
      .then((l) => { if (vigente) { setLista({ lotes: l?.lotes ?? [], hayMas: !!l?.hayMas }); setError(""); } })
      .catch((e: Error) => vigente && setError(e.message));
    return () => {
      vigente = false;
    };
  }, [ruta]);
  // Al escribir se busca cuando se para, no en cada letra.
  useEffect(() => {
    let parar: (() => void) | undefined;
    const espera = setTimeout(() => { parar = cargar(); }, filtros.texto ? 250 : 0);
    return () => {
      clearTimeout(espera);
      parar?.();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [cargar]);
  useEffect(() => void leerAlmacenes().then(setAlmacenes), []);

  const { ficha, abrir, cerrar, ruta: rutaFicha, navegacion } = useFichaDeLista(lista?.lotes ?? null, {
    cargar: (id) => api.get<FichaDeLote>(`/inventario/lotes/${id}`).then((f) => f?.lote),
    alFallar: (m) => toast(m, "err"),
  });

  const poner = (cambio: Partial<FiltrosLotes>) => setFiltros((f) => ({ ...f, ...cambio }));
  const lotes = useMemo(() => lista?.lotes ?? [], [lista]);
  const marcados = lotes.filter((l) => elegidos.has(l.id));
  const hayFiltro = ruta !== rutaLotes(SIN_FILTROS);

  function hecho(mensaje: string) {
    toast(mensaje, "ok");
    setDialogo(null);
    setElegidos(new Set());
    cargar();
  }

  const columnas = useMemo<Columna<Lote>[]>(() => {
    const marcar = (claves: string[], marcado: boolean) => setElegidos((antes) => marcarFilas(antes, claves, marcado));
    return [
      {
        clave: "marca", titulo: "", cabecera: (v) => <MarcaFilas claves={v.map((l) => l.id)} elegidos={elegidos} onMarcar={marcar} etiqueta="Elegir todos los lotes" />,
        // Marcar uno no abre su ficha.
        render: (l) => <span onClick={(e) => e.stopPropagation()}><MarcaFilas claves={[l.id]} elegidos={elegidos} onMarcar={marcar} etiqueta={`Elegir ${l.codigo}`} /></span>,
      },
      { clave: "lote", titulo: "Lote", valor: (l) => l.codigo, render: (l) => <><strong className="mono entero">{l.codigo}</strong>{l.loteProveedor && l.loteProveedor !== l.codigo && <span className="dato-menor"><span className="entero">Su lote <span className="mono">{l.loteProveedor}</span></span></span>}</> },
      { clave: "articulo", titulo: "Artículo", valor: (l) => l.articulo, render: (l) => <>{l.articulo}{l.referencia && <span className="dato-menor mono">{l.referencia}</span>}</> },
      { clave: "origen", titulo: "Procedencia", render: (l) => l.origen },
      { clave: "entrada", titulo: "Entró", valor: (l) => l.fechaAlta, render: (l) => fecha(l.fechaAlta) },
      { clave: "caducidad", titulo: "Caducidad", valor: (l) => l.caducidad ?? "", render: (l) => l.caducidad && <>{fecha(l.caducidad)}<span className="dato-menor entero">{vidaQueQueda(l.diasParaCaducar)}</span></> },
      {
        clave: "situacion", titulo: "Situación", filtro: "opciones", valor: (l) => SITUACIONES[l.situacion].nombre,
        render: (l) => <><span className={`pill ${SITUACIONES[l.situacion].clase}`}>{SITUACIONES[l.situacion].nombre}</span>{l.bloqueo && <span className="dato-menor">{l.bloqueo.motivo}</span>}</>,
      },
      { clave: "stock", titulo: "Hay", numerica: true, valor: (l) => l.stock, render: (l) => <span className="entero">{cantidadCon(l.stock, l.unidad)}</span> },
      ...(lotes.some((l) => l.reservado > 0) ? [{ clave: "reservado", titulo: "En reservas", numerica: true, valor: (l: Lote) => l.reservado, render: (l: Lote) => l.reservado > 0 && <span className="entero">{cantidadCon(l.reservado, l.unidad)}</span> }] : []),
      { clave: "valor", titulo: "Valor", numerica: true, valor: (l) => l.valor, render: (l) => eur(l.valor), suma: (t) => eur(t) },
    ];
  }, [lotes, elegidos]);
  const tabla = useTabla(columnas, lotes);

  return (
    <>
      <RutaFicha base="/lotes" {...rutaFicha} />
      {ficha?.registro ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaLote key={ficha.apertura} lote={ficha.registro} pestana={ficha.consulta.get("pestana") ?? undefined} onCerrar={cerrar} onCambio={cargar}
            onGuardado={(mensaje) => { toast(mensaje, "ok"); cargar(); cerrar(); }} />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Lotes</h1>
            <div className="acciones-lista">
              <input className="buscador" type="search" aria-label="Buscar lotes" placeholder="Buscar" value={filtros.texto} onChange={(e) => poner({ texto: e.target.value })} />
              {almacenes.length > 1 && (
                <select aria-label="Almacén" value={filtros.almacenId} onChange={(e) => poner({ almacenId: e.target.value })}>
                  <option value="">Todos los almacenes</option>
                  {almacenes.map((a) => <option key={a.id} value={a.id}>{a.nombre}</option>)}
                </select>
              )}
              <select aria-label="Caducidad" value={filtros.plazo} onChange={(e) => poner({ plazo: e.target.value as PlazoCaducidad })}>
                {PLAZOS.map((p) => <option key={p.valor} value={p.valor}>{p.nombre}</option>)}
              </select>
              <button type="button" className={filtros.bloqueados ? "btn small ghost" : "btn small secondary"} aria-pressed={filtros.bloqueados} onClick={() => poner({ bloqueados: !filtros.bloqueados })}>Solo bloqueados</button>
              <button type="button" className={filtros.agotados ? "btn small ghost" : "btn small secondary"} aria-pressed={filtros.agotados} onClick={() => poner({ agotados: !filtros.agotados })}>Incluir los agotados</button>
            </div>
          </div>
          {error && <p className="aviso error" role="alert">{error}</p>}
          {lista === null && !error && <p className="muted">Cargando…</p>}
          {lista?.hayMas && <p className="aviso" role="note">Hay más lotes de los que caben. Busca por el lote, el artículo o la procedencia para verlos.</p>}
          {marcados.length > 0 && (
            <div className="barra-elegidos" role="toolbar" aria-label="Con los lotes elegidos">
              <strong>{marcados.length === 1 ? "1 elegido" : `${marcados.length} elegidos`}</strong>
              {puede && marcados.some((l) => !l.bloqueo) && <button type="button" className="btn small" onClick={() => setDialogo("bloquear")}>Bloquear</button>}
              {puede && marcados.some((l) => l.bloqueo) && <button type="button" className="btn small secondary" onClick={() => setDialogo("desbloquear")}>Desbloquear</button>}
              <button type="button" className="btn small secondary" onClick={() => setDialogo("etiquetas")}>Etiquetas</button>
              <button type="button" className="btn small terciario" onClick={() => setElegidos(new Set())}>Quitar la selección</button>
            </div>
          )}
          {lista && (
            <div className="tarjeta-lista">
              <DataTable tabla={tabla} nombres={["lote", "lotes"]} exportarComo="lotes" claveFila={(l) => l.id} onFila={(l) => abrir(l)}
                vacio={hayFiltro ? "Ninguno coincide con la búsqueda." : "No hay ningún lote con existencias."} />
            </div>
          )}
          {dialogo === "bloquear" && <BloquearLotes lotes={marcados.filter((l) => !l.bloqueo)} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
          {dialogo === "desbloquear" && <DesbloquearLotes lotes={marcados.filter((l) => l.bloqueo)} onCerrar={() => setDialogo(null)} onHecho={hecho} />}
          {dialogo === "etiquetas" && (
            <EtiquetasArticulos ids={[...new Set(marcados.map((l) => l.productoId))]} pedidas={marcados.map((l) => ({ productoId: l.productoId, copias: Math.max(1, l.stock), lote: l.codigo, caducidad: l.caducidad }))}
              onCerrar={() => setDialogo(null)} />
          )}
        </div>
      )}
    </>
  );
}
