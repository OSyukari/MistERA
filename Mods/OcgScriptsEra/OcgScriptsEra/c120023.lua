-- Magician Girl's Robe (120023)
-- JP 20021_ブラック・マジシャン・ガール・MAXバースト.ERB (@CARD_120023)
local s,id=GetID()

function s.initial_effect(c)
	-- Cannot attack while in Maximum Mode (with 120021 on field)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_CANNOT_ATTACK)
	e0:SetCondition(s.maxcon)
	c:RegisterEffect(e0)
	-- ① If a card(s) you control would be destroyed by effect, lose 1000 DEF instead; if DEF becomes 0, destroy this card & trigger robe_rip
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_CONTINUOUS+EFFECT_TYPE_FIELD)
	e1:SetCode(EFFECT_DESTROY_REPLACE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetTarget(s.reptg)
	e1:SetValue(s.repval)
	e1:SetOperation(s.repop)
	c:RegisterEffect(e1)
end

function s.maxcon(e)
	return Duel.IsExistingMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(120021) end,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end

function s.repfilter(c,tp)
	return c:IsControler(tp) and c:IsOnField() and c:IsReason(REASON_EFFECT) and not c:IsReason(REASON_REPLACE)
end

function s.reptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then return c:IsFaceup() and c:GetDefense()>0 and eg:IsExists(s.repfilter,1,nil,tp) end
	return Duel.SelectEffectYesNo(tp,c,96)
end

function s.repval(e,c)
	return s.repfilter(c,e:GetHandlerPlayer())
end

function s.repop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetCode(EFFECT_UPDATE_DEFENSE)
	e1:SetValue(-1000)
	e1:SetReset(RESET_EVENT+RESETS_STANDARD)
	c:RegisterEffect(e1)
	if c:GetDefense()<=0 and Duel.Destroy(c,REASON_EFFECT)>0 then
		local dmg=Duel.GetFirstMatchingCard(function(tc) return tc:IsFaceup() and tc:IsCode(120021) end,tp,LOCATION_MZONE,0,nil)
		Era.Trigger(c,"robe_rip",dmg or c)
	end
end
