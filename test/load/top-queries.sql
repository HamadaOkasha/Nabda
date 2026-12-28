SET NOCOUNT ON;
SELECT TOP 9 CONCAT(q.execution_count,' x | cpu ms ',q.total_worker_time/q.execution_count/1000.0,' | reads ',q.total_logical_reads/q.execution_count,' | ',REPLACE(REPLACE(SUBSTRING(t.text,1,1100),CHAR(13),''),CHAR(10),' '))
FROM sys.dm_exec_query_stats q CROSS APPLY sys.dm_exec_sql_text(q.sql_handle) t
WHERE q.execution_count>5 AND t.text LIKE '%[[]%' AND t.text NOT LIKE '%dm_exec%' ORDER BY q.total_worker_time DESC
