import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { api } from "../lib/cliente";
import { useToast } from "../lib/toast";
import { cantidad, eurPrecio } from "../lib/format";
import { esIgic } from "../lib/impuestos";
import { DataTable, useTabla, type Columna } from "../components/DataTable";
import { FichaEnPagina } from "../components/Ficha";
import { RutaFicha, useFichaDeLista } from "../lib/ruta";
import { CLASES_ARTICULO, margen, nombreClase, type Articulo, type ClaseArticulo, type FamiliaArticulo, type PaginaArticulos } from "../lib/articulos";
import { FichaArticulo } from "./FichaArticulo";

type Uso = "" | "Venta" | "Compra";
const SIN_FAMILIA = "ninguna";

const usoDe = (a: Articulo) => (a.seVende && a.seCompra ? "Compra y venta" : a.seVende ? "Solo venta" : a.seCompra ? "Solo compra" : "Ninguno");

/**
 * Artículos del grupo: busca en servidor por código, nombre, alias, descripción corta o código de barras, con filtros de
 * familia (con sus subfamilias), clase, uso (se vende / se compra) y bajas. La ficha se abre a página completa (/productos/{id}, /productos/nuevo).
 */
export function Productos() {
  const toast = useToast();
  const [pagina, setPagina] = useState<PaginaArticulos | null>(null);
  const [familias, setFamilias] = useState<FamiliaArticulo[]>([]);
  const [error, setError] = useState("");
  const [texto, setTexto] = useState("");
  const [familia, setFamilia] = useState("");
  const [clase, setClase] = useState<ClaseArticulo | "">("");
  const [uso, setUso] = useState<Uso>("");
  const [verBajas, setVerBajas] = useState(false);

  const cargar = useCallback(() => {
    const p = new URLSearchParams();
    if (texto.trim()) p.set("texto", texto.trim());
    if (familia === SIN_FAMILIA) p.set("sinFamilia", "true");
    else if (familia) p.set("familiaId", familia);
    if (clase) p.set("clase", clase);
    if (uso) p.set("uso", uso);
    if (verBajas) p.set("incluirInactivos", "true");
    p.set("tamanoPagina", "200");
    api
      .get<PaginaArticulos>(`/productos/buscar?${p.toString()}`)
      .then((r) => {
        setPagina(r);
        setError("");
      })
      .catch((e: Error) => setError(e.message));
  }, [texto, familia, clase, uso, verBajas]);

  // Rebusca al cambiar los filtros, con un pequeño retardo mientras se escribe.
  const primera = useRef(true);
  useEffect(() => {
    const t = setTimeout(cargar, primera.current ? 0 : 250);
    primera.current = false;
    return () => clearTimeout(t);
  }, [cargar]);

  useEffect(() => {
    api.get<FamiliaArticulo[]>("/familias").then((f) => setFamilias(Array.isArray(f) ? f : [])).catch(() => setFamilias([]));
  }, []);

  // Alta copiada de otro artículo («Duplicar»).
  const [copia, setCopia] = useState<Articulo | null>(null);
  const articulos = pagina?.elementos ?? null;
  const { ficha, abrir, cerrar, ruta, navegacion } = useFichaDeLista(articulos, {
    cargar: (id) => api.get<Articulo>(`/productos/${id}`),
    alFallar: (m) => toast(m, "err"),
  });
  const abrirPorId = (id: string) => {
    api.get<Articulo>(`/productos/${id}`).then((a) => abrir(a)).catch((e: Error) => toast(e.message || "No se pudo abrir el artículo.", "err"));
  };

  const columnas: Columna<Articulo>[] = useMemo(
    () => [
      { clave: "codigo", titulo: "Código", valor: (a) => a.referencia, render: (a) => <span className="mono">{a.referencia}</span> },
      {
        clave: "nombre",
        titulo: "Artículo",
        valor: (a) => a.nombre,
        render: (a) => (
          <>
            <strong>{a.nombre}</strong>
            {!a.activo && <span className="pill err marca-baja">De baja</span>}
          </>
        ),
      },
      { clave: "clase", titulo: "Clase", filtro: "opciones", valor: (a) => nombreClase(a.clase), render: (a) => nombreClase(a.clase) },
      { clave: "familia", titulo: "Familia", filtro: "opciones", valor: (a) => a.familia ?? "", render: (a) => a.familia ?? "—" },
      { clave: "uso", titulo: "Uso", filtro: "opciones", valor: usoDe, render: usoDe },
      { clave: "venta", titulo: "Venta", numerica: true, valor: (a) => a.precioUnitario, render: (a) => eurPrecio(a.precioUnitario) },
      { clave: "iva", titulo: "IVA", numerica: true, valor: (a) => a.porcentajeIva, render: (a) => `${esIgic(a.codigoIva) ? "IGIC " : ""}${cantidad(a.porcentajeIva)} %` },
      {
        clave: "margen",
        titulo: "Margen",
        numerica: true,
        valor: (a) => (a.precioCompra ? margen(a.precioUnitario, a.precioCompra) ?? 0 : 0),
        render: (a) => {
          const m = margen(a.precioUnitario, a.precioCompra);
          return m === null || !a.precioCompra ? "—" : <span className={m < 0 ? "neg" : undefined}>{m.toLocaleString("es-ES")} %</span>;
        },
      },
      { clave: "stock", titulo: "Stock", numerica: true, valor: (a) => (a.controlarStock ? a.stock : 0), render: (a) => (a.controlarStock ? cantidad(a.stock) : "—") },
    ],
    [],
  );
  const tabla = useTabla(columnas, articulos ?? []);
  const hayFiltro = !!(texto || familia || clase || uso);

  return (
    <>
      <RutaFicha base="/productos" {...ruta} />
      {ficha ? (
        <FichaEnPagina {...navegacion(tabla.visibles)}>
          <FichaArticulo
            key={ficha.apertura}
            articulo={ficha.registro}
            copiaDe={ficha.registro ? null : copia}
            pestana={ficha.consulta.get("pestana") ?? undefined}
            onCerrar={cerrar}
            onDuplicar={(a) => {
              setCopia(a);
              abrir(null);
            }}
            onAbrirArticulo={abrirPorId}
            onGuardado={(_, mensaje) => {
              cerrar();
              toast(mensaje, "ok");
              cargar();
            }}
            onCambio={cargar}
          />
        </FichaEnPagina>
      ) : (
        <div>
          <div className="cabecera-lista">
            <h1>Artículos</h1>
            <div className="acciones-lista">
              <button type="button" className={verBajas ? "btn small ghost" : "btn small secondary"} aria-pressed={verBajas} onClick={() => setVerBajas((v) => !v)}>
                {verBajas ? "Mostrando bajas" : "Incluir bajas"}
              </button>
              <button className="btn small" onClick={() => { setCopia(null); abrir(null); }}>+ Nuevo artículo</button>
            </div>
          </div>

          <div className="acciones-lista filtros-lista">
            <div className="segmentado" role="group" aria-label="Uso del artículo">
              {([["", "Todos"], ["Venta", "Se venden"], ["Compra", "Se compran"]] as [Uso, string][]).map(([valor, nombre]) => (
                <button key={nombre} type="button" className={uso === valor ? "activo" : ""} aria-pressed={uso === valor} onClick={() => setUso(valor)}>
                  {nombre}
                </button>
              ))}
            </div>
            <input className="buscador" type="search" aria-label="Buscar artículos" placeholder="Buscar" value={texto} onChange={(e) => setTexto(e.target.value)} />
            <select aria-label="Familia" value={familia} onChange={(e) => setFamilia(e.target.value)}>
              <option value="">Todas las familias</option>
              <option value={SIN_FAMILIA}>Sin familia</option>
              {familias.map((f) => (
                <option key={f.id} value={f.id}>{f.rutaCompleta || f.nombre}</option>
              ))}
            </select>
            <select aria-label="Clase" value={clase} onChange={(e) => setClase(e.target.value as ClaseArticulo | "")}>
              <option value="">Todas las clases</option>
              {CLASES_ARTICULO.map((c) => (
                <option key={c.valor} value={c.valor}>{c.nombre}</option>
              ))}
            </select>
          </div>

          {error && <p style={{ color: "var(--neg)" }}>{error}</p>}
          {articulos === null && !error && <p className="muted">Cargando…</p>}

          {articulos && (
            <div className="tarjeta-lista">
              <DataTable
                tabla={tabla}
                nombres={["artículo", "artículos"]}
                totalEnServidor={pagina?.total}
                claveFila={(a) => a.id}
                onFila={(a) => abrir(a)}
                vacio={hayFiltro ? "Ninguno coincide con la búsqueda." : "Aún no hay artículos. Da de alta el primero."}
              />
            </div>
          )}
        </div>
      )}
    </>
  );
}
