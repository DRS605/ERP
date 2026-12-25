// Marco de la interfaz React (estilo B «Puesto de mando»): carril oscuro con las áreas, submenú del área con sus
// pantallas en grupos, pestañas de trabajo arriba (con «Ir a… Ctrl K», avisos y la cuenta), la pantalla y una
// barra de estado con la empresa, el ejercicio, la modalidad de facturación y la conexión. Cada pestaña de trabajo
// conserva su pantalla montada (con su estado) al pasar a otra.
import { Navigate, NavLink, useLocation, useNavigate, type RouteObject } from "react-router-dom";
import { useEffect, useMemo, useRef, useState } from "react";
import { useAuth } from "../lib/auth";
import { api } from "../lib/cliente";
import { sesion } from "../lib/sesion";
import { AREAS, areasDeRuta, baseDeRuta, nombreDePantalla, type Area } from "../lib/navegacion";
import { AvisoVerifactu } from "./AvisoVerifactu";
import { Logo } from "./Logo";
import { Icono } from "./Icono";
import { BuscadorGlobal } from "./BuscadorGlobal";
import { PantallasDeTrabajo, ProveedorPestanas, usePestanasTrabajo } from "./PestanasTrabajo";
import { anioActual } from "../lib/hoy";

const MODALIDADES: Record<string, string> = { NoVerifactu: "Sin remisión a la AEAT", Verifactu: "VERI*FACTU", Sii: "SII" };

function alternarTema() {
  const raiz = document.documentElement;
  const oscuro = raiz.getAttribute("data-theme") === "dark";
  if (oscuro) raiz.removeAttribute("data-theme");
  else raiz.setAttribute("data-theme", "dark");
  try {
    localStorage.setItem("tema", oscuro ? "light" : "dark");
  } catch {
    /* ignore */
  }
}

const iniciales = (nombre?: string) =>
  (nombre ?? "")
    .split(/\s+/)
    .filter(Boolean)
    .slice(0, 2)
    .map((p) => p[0]!.toUpperCase())
    .join("") || "·";

/** Entrada del submenú activa: la de la ruta actual (con su consulta si la lleva, p. ej. ?categoria=fiscal). */
function esActiva(a: string, pathname: string, search: string) {
  const [ruta, consulta] = a.split("?");
  if (baseDeRuta(pathname) !== ruta) return false;
  return consulta ? search.includes(consulta) : !search.includes("categoria=");
}

/** Pantallas cuya ficha es la de alguien; las demás fichas llevan el icono de documento y los artículos, el suyo. */
const DE_PERSONAS = ["/clientes", "/proveedores", "/acreedores", "/comerciales", "/agricultores", "/transportistas"];
const iconoPestana = (p: { clave: string; ficha: boolean }) =>
  !p.ficha ? "doc" : p.clave === "/productos" ? "compras" : DE_PERSONAS.includes(p.clave) ? "ficha" : "doc";

export function Shell({ rutas }: { rutas: RouteObject[] }) {
  return (
    <ProveedorPestanas rutas={rutas}>
      <Marco rutas={rutas} />
    </ProveedorPestanas>
  );
}

function Marco({ rutas }: { rutas: RouteObject[] }) {
  const { usuario, empresa, salir } = useAuth();
  const { pathname, search } = useLocation();
  const navegar = useNavigate();
  const [clave, setClave] = useState(() => areasDeRuta(pathname + search)[0]?.clave ?? "inicio");
  const [submenuMovil, setSubmenuMovil] = useState(false);
  const [buscando, setBuscando] = useState(false);
  const [cuenta, setCuenta] = useState(false);
  const [noLeidos, setNoLeidos] = useState(0);
  const [modalidad, setModalidad] = useState<string | null>(null);
  const [conectado, setConectado] = useState(() => (typeof navigator === "undefined" ? true : navigator.onLine !== false));
  const menuCuenta = useRef<HTMLDivElement>(null);
  const pestanas = usePestanasTrabajo();
  const destinoDe = pestanas?.destinoDe ?? ((a: string) => a);

  // Al cambiar de pantalla, el submenú sigue en el área elegida si la contiene; si no, pasa a la suya.
  useEffect(() => {
    const suyas = areasDeRuta(pathname);
    setClave((actual) => (suyas.some((a) => a.clave === actual) || suyas.length === 0 ? actual : suyas[0].clave));
    setSubmenuMovil(false);
    setCuenta(false);
  }, [pathname]);

  useEffect(() => {
    function alPulsar(e: KeyboardEvent) {
      if ((e.ctrlKey || e.metaKey) && !e.altKey && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setBuscando(true);
      }
    }
    window.addEventListener("keydown", alPulsar);
    return () => window.removeEventListener("keydown", alPulsar);
  }, []);

  useEffect(() => {
    api.get<{ total: number }>("/avisos/no-leidos").then((r) => setNoLeidos(r?.total ?? 0)).catch(() => setNoLeidos(0));
    api.get<{ modalidadFacturacion?: string; zona?: string }>("/empresas/actual").then((e) => {
      sesion.ponerZona(e?.zona);
      setModalidad(e?.modalidadFacturacion ?? null);
    }).catch(() => setModalidad(null));
  }, [empresa?.id]);

  useEffect(() => {
    const on = () => setConectado(true);
    const off = () => setConectado(false);
    window.addEventListener("online", on);
    window.addEventListener("offline", off);
    return () => {
      window.removeEventListener("online", on);
      window.removeEventListener("offline", off);
    };
  }, []);

  useEffect(() => {
    if (!cuenta) return;
    const fuera = (e: MouseEvent) => {
      if (menuCuenta.current && !menuCuenta.current.contains(e.target as Node)) setCuenta(false);
    };
    document.addEventListener("mousedown", fuera);
    return () => document.removeEventListener("mousedown", fuera);
  }, [cuenta]);

  const area = useMemo<Area>(() => AREAS.find((a) => a.clave === clave) ?? AREAS[0], [clave]);
  const arriba = AREAS.filter((a) => !a.alPie);
  const abajo = AREAS.filter((a) => a.alPie);

  function elegirArea(a: Area) {
    setClave(a.clave);
    setSubmenuMovil(true);
    if (a.clave === "inicio") navegar("/inicio");
  }

  const botonArea = (a: Area) => (
    <button
      key={a.clave}
      type="button"
      className={`carril-area${a.clave === area.clave ? " activa" : ""}`}
      aria-current={a.clave === area.clave ? "true" : undefined}
      onClick={() => elegirArea(a)}
    >
      <Icono nombre={a.clave} tam={19} />
      <span>{a.corta ?? a.etiqueta}</span>
    </button>
  );

  return (
    <div className="marco">
      <nav className="carril" aria-label="Áreas">
        <NavLink to="/inicio" className="carril-logo" aria-label="Core Evolution, inicio">
          <Logo tam={34} titulo="" />
        </NavLink>
        {arriba.map(botonArea)}
        <span className="carril-hueco" />
        {abajo.map(botonArea)}
      </nav>

      <nav className={`submenu${submenuMovil ? " abierto" : ""}`} aria-label={area.etiqueta}>
        <div className="submenu-cabecera">
          <strong>{area.etiqueta}</strong>
          <span>{empresa?.razonSocial}</span>
        </div>
        {area.grupos.map((g) => (
          <div key={g.titulo} className="submenu-grupo">
            <span className="submenu-titulo">{g.titulo}</span>
            {g.entradas.map((x) => {
              const activa = esActiva(x.a, pathname, search);
              return (
                <NavLink key={x.a} to={destinoDe(x.a)} className={() => (activa ? "activa" : "")} aria-current={activa ? "page" : undefined}>
                  {x.etiqueta}
                </NavLink>
              );
            })}
          </div>
        ))}
      </nav>
      <div className={`submenu-velo${submenuMovil ? " visible" : ""}`} onClick={() => setSubmenuMovil(false)} aria-hidden="true" />

      <div className="marco-trabajo">
        <div className="barra-superior">
          <button type="button" className="boton-submenu" onClick={() => setSubmenuMovil((v) => !v)} aria-label="Menú del área">
            <Icono nombre="menu" tam={16} />
          </button>
          <PestanasDeTrabajo />
          <div className="barra-herramientas">
            <button type="button" className="boton-ir-a" onClick={() => setBuscando(true)} aria-keyshortcuts="Control+K">
              <Icono nombre="buscar" tam={14} />
              <span className="texto">Ir a…</span>
              <kbd aria-hidden="true">Ctrl K</kbd>
            </button>
            <NavLink to="/avisos" className="boton-icono" aria-label={noLeidos > 0 ? `Avisos: ${noLeidos} sin leer` : "Avisos"}>
              <Icono nombre="campana" tam={15} />
              {noLeidos > 0 && <span className="punto-aviso" />}
            </NavLink>
            <button type="button" className="boton-icono" onClick={alternarTema} aria-label="Cambiar tema">
              <Icono nombre="tema" tam={15} />
            </button>
            <div className="cuenta" ref={menuCuenta}>
              <button
                type="button"
                className="boton-cuenta"
                aria-haspopup="menu"
                aria-expanded={cuenta}
                aria-label={`${usuario?.nombre ?? "Mi cuenta"}, mi cuenta`}
                onClick={() => setCuenta((v) => !v)}
              >
                {iniciales(usuario?.nombre)}
              </button>
              {cuenta && (
                <div className="menu-cuenta" role="menu">
                  <div className="menu-cuenta-quien">
                    <strong>{usuario?.nombre}</strong>
                    <span>{empresa?.razonSocial}</span>
                  </div>
                  <a role="menuitem" href="/">Interfaz clásica</a>
                  <button role="menuitem" type="button" onClick={salir}>Salir</button>
                </div>
              )}
            </div>
          </div>
        </div>

        <AvisoVerifactu empresaId={empresa?.id} activo={modalidad === "Verifactu" && sesion.tienePermiso("factura.leer")} />
        <main className="marco-pantalla">
          <PantallasDeTrabajo rutas={rutas} />
        </main>

        <footer className="barra-estado">
          <span>{empresa?.razonSocial}</span>
          <span className="solo-ancho">Ejercicio {anioActual()}</span>
          {modalidad && <span className="solo-ancho">{MODALIDADES[modalidad] ?? modalidad}</span>}
          <span className="solo-ancho">Nueva interfaz · vista previa</span>
          <span className="hueco" />
          <span className={`conexion${conectado ? "" : " sin"}`}>{conectado ? "Conectado" : "Sin conexión"}</span>
        </footer>
      </div>

      {buscando && <BuscadorGlobal onCerrar={() => setBuscando(false)} />}
      {/* Una dirección que no es de ninguna pantalla lleva al panel. */}
      {pestanas && pestanas.activa === null && <Navigate to="/inicio" replace />}
    </div>
  );
}

function PestanasDeTrabajo() {
  const ctx = usePestanasTrabajo();
  const navegar = useNavigate();
  const barra = useRef<HTMLDivElement>(null);
  const activa = ctx?.activa;
  // La pestaña que se ve, siempre a la vista en la barra.
  useEffect(() => {
    barra.current?.querySelector(".pestana-trabajo.activa")?.scrollIntoView?.({ block: "nearest", inline: "nearest" });
  }, [activa]);
  if (!ctx) return <div className="pestanas-trabajo" />;
  return (
    <div className="pestanas-trabajo" role="tablist" aria-label="Pestañas de trabajo" ref={barra}>
      {ctx.pestanas.map((p) => {
        const activa = p.clave === ctx.activa;
        const pantalla = nombreDePantalla(p.clave);
        return (
          <div key={p.clave} className={`pestana-trabajo${activa ? " activa" : ""}`}>
            <button type="button" role="tab" aria-selected={activa} onClick={() => navegar(p.destino)} title={p.ficha ? `${pantalla} · ${p.titulo}` : p.titulo}>
              <Icono nombre={iconoPestana(p)} tam={14} />
              <span>{p.titulo}</span>
            </button>
            <button type="button" className="cerrar-pestana" aria-label={`Cerrar ${p.titulo}`} onClick={() => ctx.cerrar(p.clave)}>
              <Icono nombre="cerrar" tam={12} />
            </button>
          </div>
        );
      })}
    </div>
  );
}
