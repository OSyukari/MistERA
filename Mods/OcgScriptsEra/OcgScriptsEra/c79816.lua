local s,id=GetID()
local S=Era.Swarm
function s.search(tc) return S.lswarm(tc) and Era.IsFemale(tc) and tc:IsAbleToHand() end
function s.slave(tc) return tc:IsFaceup() and tc:IsSetCard(SET_SLAVELSWARM) end
function s.initial_effect(c)
	local e=Effect.CreateEffect(c)
	e:SetType(EFFECT_TYPE_ACTIVATE)
	e:SetCode(EVENT_FREE_CHAIN)
	e:SetCountLimit(1,id+EFFECT_COUNT_CODE_OATH)
	e:SetOperation(function(e,tp)
		if c:IsRelateToEffect(e) and Duel.IsExistingMatchingCard(s.search,tp,LOCATION_DECK,0,1,nil) and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
			Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
			S.add(Duel.SelectMatchingCard(tp,s.search,tp,LOCATION_DECK,0,1,1,nil),tp)
		end
	end)
	c:RegisterEffect(e)
	local a=Effect.CreateEffect(c)
	a:SetType(EFFECT_TYPE_FIELD)
	a:SetRange(LOCATION_SZONE)
	a:SetCode(EFFECT_ADD_SETCODE)
	a:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	a:SetTarget(function(_,tc) return Era.IsFemale(tc) end)
	a:SetValue(SET_LSWARM)
	c:RegisterEffect(a)
	local l=a:Clone()
	l:SetCode(EFFECT_CHANGE_LEVEL)
	l:SetTargetRange(LOCATION_MZONE,0)
	l:SetTarget(function(e,tc) return tc:GetOwner()~=e:GetHandlerPlayer() and not tc:IsType(TYPE_XYZ+TYPE_LINK) end)
	l:SetValue(4)
	c:RegisterEffect(l)
	local up=Effect.CreateEffect(c)
	up:SetDescription(aux.Stringid(id,2))
	up:SetType(EFFECT_TYPE_IGNITION)
	up:SetProperty(EFFECT_FLAG_CARD_TARGET)
	up:SetRange(LOCATION_SZONE)
	up:SetCountLimit(1,id+20000000)
	up:SetTarget(function(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
		if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.slave(chkc) end
		if chk==0 then return Duel.IsExistingTarget(s.slave,tp,LOCATION_MZONE,0,1,nil) end
		Duel.SelectTarget(tp,s.slave,tp,LOCATION_MZONE,0,1,1,nil)
	end)
	up:SetOperation(function(e,tp)
		local tc=Duel.GetFirstTarget()
		if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() and c:IsRelateToEffect(e) then S.change(tc,c,EFFECT_UPDATE_LEVEL,4,true) end
	end)
	c:RegisterEffect(up)
end
