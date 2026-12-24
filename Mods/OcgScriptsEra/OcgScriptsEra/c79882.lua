-- Magical Dick (79882)
-- JP 79882_マジカルチンポ.ERB
local s,id=GetID()

local function has_giant_penis(tp)
	return EraDuelistAttack and (EraDuelistAttack[tp] or 0)>=2500
end

function s.initial_effect(c)
	c:SetUniqueOnField(1,0,id)
	-- Equip only to "Duelist" (9990) you control
	local e0=Effect.CreateEffect(c)
	e0:SetCategory(CATEGORY_EQUIP)
	e0:SetType(EFFECT_TYPE_ACTIVATE)
	e0:SetCode(EVENT_FREE_CHAIN)
	e0:SetProperty(EFFECT_FLAG_CARD_TARGET+EFFECT_FLAG_CONTINUOUS_TARGET)
	e0:SetTarget(s.eqtg)
	e0:SetOperation(s.eqop)
	c:RegisterEffect(e0)
	local eqlim=Effect.CreateEffect(c)
	eqlim:SetType(EFFECT_TYPE_SINGLE)
	eqlim:SetCode(EFFECT_EQUIP_LIMIT)
	eqlim:SetProperty(EFFECT_FLAG_CANNOT_DISABLE)
	eqlim:SetValue(s.eqlimit)
	c:RegisterEffect(eqlim)
	-- ① Equipped monster's ATK becomes 2x original ATK (3x with giant penis)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_EQUIP)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	-- ② Piercing
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_EQUIP)
	e2:SetCode(EFFECT_PIERCE)
	c:RegisterEffect(e2)
	-- ②b Full immunity with giant penis
	local e2b=Effect.CreateEffect(c)
	e2b:SetType(EFFECT_TYPE_EQUIP)
	e2b:SetCode(EFFECT_IMMUNE_EFFECT)
	e2b:SetCondition(function(e) return has_giant_penis(e:GetHandlerPlayer()) end)
	e2b:SetValue(function(e,te) return te:GetOwnerPlayer()~=e:GetHandlerPlayer() end)
	c:RegisterEffect(e2b)
	-- ③ Cannot be destroyed by opponent's card effects while you control "Duelist" and have giant penis
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_INDESTRUCTABLE_EFFECT)
	e3:SetRange(LOCATION_SZONE)
	e3:SetCondition(s.indcon)
	e3:SetValue(aux.indoval)
	c:RegisterEffect(e3)
	-- Reaction effect during End Phase
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e4:SetCode(EVENT_PHASE+PHASE_END)
	e4:SetRange(LOCATION_SZONE)
	e4:SetCountLimit(1)
	e4:SetCondition(function(e) return e:GetHandler():IsFaceup() and e:GetHandler():GetEquipTarget()~=nil end)
	e4:SetOperation(s.reactop)
	c:RegisterEffect(e4)
end

function s.eqlimit(e,c)
	return c:IsControler(e:GetHandlerPlayer()) and c:IsCode(9990)
end

function s.eqfilter(c)
	return c:IsFaceup() and c:IsCode(9990)
end

function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(tp) and s.eqfilter(chkc) end
	if chk==0 then return Duel.IsExistingTarget(s.eqfilter,tp,LOCATION_MZONE,0,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	Duel.SelectTarget(tp,s.eqfilter,tp,LOCATION_MZONE,0,1,1,nil)
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,e:GetHandler(),1,0,0)
end

function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local tc=Duel.GetFirstTarget()
	if c:IsRelateToEffect(e) and tc and tc:IsRelateToEffect(e) and tc:IsFaceup() then
		Duel.Equip(tp,c,tc)
	end
end

function s.atkval(e,c)
	local base=c:GetBaseAttack()
	if base<=0 then base=c:GetTextAttack() end
	if base<0 then base=0 end
	if has_giant_penis(e:GetHandlerPlayer()) then
		return base*2
	end
	return base
end

function s.indcon(e)
	local tp=e:GetHandlerPlayer()
	return has_giant_penis(tp)
		and Duel.IsExistingMatchingCard(s.eqfilter,tp,LOCATION_MZONE,0,1,nil)
end

function s.reactop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if Era.DuelistCode(1-tp)>0 then
		Era.Trigger(c,"react",nil,0,nil,tp,0)
	end
end
