--79606 絶頂へのカウントダウン (Countdown to Climax)
local s,id=GetID()
function s.initial_effect(c)
	--① 20 turns after activation (decrementing each of your Standby Phases), opponent's LP becomes 0
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
end

function s.activate(e,tp,eg,ep,ev,re,r,rp)
	if Duel.GetFlagEffect(tp,id)>0 then return end
	Duel.RegisterFlagEffect(tp,id,0,0,1,20)
	local e1=Effect.CreateEffect(e:GetHandler())
	e1:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e1:SetCode(EVENT_PHASE+PHASE_STANDBY)
	e1:SetCountLimit(1)
	e1:SetCondition(function(eff,p) return Duel.GetTurnPlayer()==p end)
	e1:SetOperation(s.cdop)
	Duel.RegisterEffect(e1,tp)
end
function s.cdop(e,tp,eg,ep,ev,re,r,rp)
	local rem=Duel.GetFlagEffectLabel(tp,id)-1
	Duel.SetFlagEffectLabel(tp,id,rem)
	if rem<=0 then
		Era.Trigger(e:GetOwner(),"countdown",nil,0,e:GetOwner())
		Duel.SetLP(1-tp,0)
		e:Reset()
	end
end
