import os,sys
from pyftpdlib.authorizers import DummyAuthorizer
from pyftpdlib.handlers import FTPHandler, ThrottledDTPHandler
from pyftpdlib.servers import FTPServer
root=sys.argv[1]
a=DummyAuthorizer(); a.add_user('tester','Made-Up-1',root,perm='elradfmwMT')
class D(ThrottledDTPHandler): write_limit=100*1024
class H(FTPHandler): authorizer=a; dtp_handler=D
FTPServer(('127.0.0.1',2121),H).serve_forever()
