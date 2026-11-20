package org.jupnp;
/** DEV STAND-IN ONLY: jupnp (UPnP port mapping for Forge's own online play). Not used by our bridge. */
public class UpnpServiceImpl implements UpnpService {
    public UpnpServiceImpl(UpnpServiceConfiguration c) {}
    public void startup() {}
    public void shutdown() {}
    public org.jupnp.registry.Registry getRegistry() { return listener -> {}; }
    public org.jupnp.controlpoint.ControlPoint getControlPoint() { return () -> {}; }
}
