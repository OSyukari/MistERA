-- 59453 Broodbeast of the Abyssal Womb (ブルードビースト・オブ・アビサル・ウーム / 胎獄の異形胎獣)
local s,id=GetID()

function s.initial_effect(c)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,s.mfilter,1,1)
	-- Material check: record age (1/2/3 for original Level 2/4/6)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetCode(EFFECT_MATERIAL_CHECK)
	e0:SetValue(s.matcheck)
	c:RegisterEffect(e0)
	-- ① ATK boost = original Level x 150 (= age x 300)
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetLabelObject(e0)
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	-- ① Once per turn indestructible by battle or effect if original Level 6 (age >= 3)
	local e1b=Effect.CreateEffect(c)
	e1b:SetType(EFFECT_TYPE_SINGLE)
	e1b:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1b:SetRange(LOCATION_MZONE)
	e1b:SetCode(EFFECT_INDESTRUCTABLE_COUNT)
	e1b:SetCountLimit(1)
	e1b:SetLabelObject(e0)
	e1b:SetCondition(s.indcon)
	e1b:SetValue(s.indval)
	c:RegisterEffect(e1b)
	-- ② Target 1 face-up opponent monster; reduce its ATK by age x 300 until end of turn
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_ATKCHANGE)
	e2:SetType(EFFECT_TYPE_IGNITION)
	e2:SetProperty(EFFECT_FLAG_CARD_TARGET)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id)
	e2:SetLabelObject(e0)
	e2:SetCondition(s.debcon)
	e2:SetTarget(s.debtg)
	e2:SetOperation(s.debop)
	c:RegisterEffect(e2)
end

function s.mfilter(c)
	return c:IsLinkCode(159450,159451,159452)
end

function s.matcheck(e,c)
	local g=c:GetMaterial()
	local age=0
	for mc in aux.Next(g) do
		local a=Era.WombPrison.AgeFromCode(mc:GetOriginalCode())
		if a==0 and mc:GetOriginalLevel()>0 then a=math.floor(mc:GetOriginalLevel()/2) end
		if a>age then age=a end
	end
	e:SetLabel(age)
end

function s.atkval(e,c)
	local age=e:GetLabelObject():GetLabel()
	return age*300
end

function s.indcon(e)
	return e:GetLabelObject():GetLabel()>=3
end
function s.indval(e,re,r,rp)
	return (r&(REASON_BATTLE+REASON_EFFECT))~=0
end

function s.debcon(e,tp,eg,ep,ev,re,r,rp)
	return e:GetLabelObject():GetLabel()>0
end
function s.debtg(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
	if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsControler(1-tp) and chkc:IsFaceup() end
	if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,0,LOCATION_MZONE,1,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_FACEUP)
	Duel.SelectTarget(tp,Card.IsFaceup,tp,0,LOCATION_MZONE,1,1,nil)
end
function s.debop(e,tp,eg,ep,ev,re,r,rp)
	local tc=Duel.GetFirstTarget()
	local age=e:GetLabelObject():GetLabel()
	if tc and tc:IsRelateToEffect(e) and tc:IsFaceup() and age>0 then
		local e1=Effect.CreateEffect(e:GetHandler())
		e1:SetType(EFFECT_TYPE_SINGLE)
		e1:SetCode(EFFECT_UPDATE_ATTACK)
		e1:SetValue(-age*300)
		e1:SetReset(RESET_EVENT+RESETS_STANDARD+RESET_PHASE+PHASE_END)
		tc:RegisterEffect(e1)
	end
end
