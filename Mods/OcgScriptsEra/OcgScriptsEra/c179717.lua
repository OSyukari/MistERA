-- E.R.ANSOM Photo (generated Quick-Play Spell)
local s,id=GetID()
function s.initial_effect(c)
	-- ① Opponent chooses 1 of 3 effects
	local e1=Effect.CreateEffect(c)
	e1:SetCategory(CATEGORY_DRAW+CATEGORY_RECOVER)
	e1:SetType(EFFECT_TYPE_ACTIVATE)
	e1:SetCode(EVENT_FREE_CHAIN)
	e1:SetOperation(s.activate)
	c:RegisterEffect(e1)
	-- ② If banished: publish online and vanish from the Duel
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e2:SetProperty(EFFECT_FLAG_DELAY)
	e2:SetCode(EVENT_REMOVE)
	e2:SetOperation(s.rmop)
	c:RegisterEffect(e2)
end
function s.activate(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local op=Duel.SelectOption(1-tp,aux.Stringid(id,0),aux.Stringid(id,1),aux.Stringid(id,2))
	if op==0 then
		Duel.Draw(tp,1,REASON_EFFECT)
		Duel.Recover(tp,1000,REASON_EFFECT)
	elseif op==1 then
		Era.MC.create(1-tp,LOCATION_HAND,2,Era.MC.standard)
	else
		Era.Trigger(c,"publish",nil,0,nil,tp)
		if c:IsRelateToEffect(e) then
			c:CancelToGrave()
			Duel.SendtoDeck(c,nil,-2,REASON_EFFECT)
		end
	end
end
function s.rmop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"banish_publish",nil,0,nil,tp)
	if c:IsRelateToEffect(e) then
		Duel.SendtoDeck(c,nil,-2,REASON_EFFECT)
	end
end
