using System;

public interface IUI
{
    void Enter();
    void Exit(Action action);
}