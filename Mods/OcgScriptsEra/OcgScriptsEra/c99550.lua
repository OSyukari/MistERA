-- Aphrodisiac Wind
local s,id=c99550,99550
function s.initial_effect(c)
	local activate=Effect.CreateEffect(c)
	activate:SetType(EFFECT_TYPE_ACTIVATE)
	activate:SetCode(EVENT_FREE_CHAIN)
	activate:SetOperation(s.wind)
	c:RegisterEffect(activate)
	local standby=Effect.CreateEffect(c)
	standby:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_TRIGGER_F)
	standby:SetCode(EVENT_PHASE+PHASE_STANDBY)
	standby:SetRange(LOCATION_SZONE)
	standby:SetCountLimit(1)
	standby:SetOperation(s.wind)
	c:RegisterEffect(standby)
	local lock=Effect.CreateEffect(c)
	lock:SetType(EFFECT_TYPE_FIELD)
	lock:SetCode(EFFECT_CANNOT_SPECIAL_SUMMON)
	lock:SetRange(LOCATION_SZONE)
	lock:SetProperty(EFFECT_FLAG_PLAYER_TARGET)
	lock:SetTargetRange(0,1)
	lock:SetCondition(function(e)
		local tp=e:GetHandlerPlayer()
		return Era.IsFemaleOpponentDuelist(tp) and s.isWind(1-tp)
	end)
	c:RegisterEffect(lock)
	local rewrite=Effect.CreateEffect(c)
	rewrite:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_QUICK_F)
	rewrite:SetRange(LOCATION_SZONE)
	rewrite:SetCode(EVENT_CHAINING)
	rewrite:SetCondition(function(e,tp,eg,ep,ev,re)
		return re:IsHasType(EFFECT_TYPE_ACTIVATE) and re:GetHandler():IsCode(79846)
			and Duel.IsChainDisablable(ev)
	end)
	rewrite:SetOperation(s.rewrite)
	c:RegisterEffect(rewrite)
end
function s.isWind(p)
	return Era.Get("duelist_attribute",p,Era.DuelistCode(p))&ATTRIBUTE_WIND~=0
end
function s.wind(e,tp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not Era.IsFemaleOpponentDuelist(tp) then return end
	local p=1-tp
	if Era.Get("duelist_aroused",p,Era.DuelistCode(p))==0 then
		Era.Trigger(c,"wind",nil,0,c)
	else
		Era.MC.create(p,LOCATION_HAND,1,s.isWind(p) and 79846 or Era.MC.standard)
	end
end
function s.rewrite(e,tp,eg,ep,ev)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or not Duel.GetChainInfo(ev,CHAININFO_TRIGGERING_EFFECT) then return end
	Duel.ChangeChainOperation(ev,function()
		local p=1-tp
		if Era.DuelistCode(p)==0 then return end
		local count=Duel.GetMatchingGroupCount(Card.IsCode,p,LOCATION_GRAVE,0,nil,79846)
		local code=Era.DuelistCode(p)
		local choice=count>=10 and Era.Get("wind_rank",p,code)>=6
		Era.Trigger(c,"rewrite",nil,count,c)
		if choice then
			if Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
				Era.MC.create(p,LOCATION_DECK,1,79846)
				Era.MC.create(tp,LOCATION_DECK,1,79846)
			else
				Duel.Win(p,0x44)
			end
		end
	end)
end
