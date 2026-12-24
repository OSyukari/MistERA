-- Mistress of Succubus Magia (59854)
local s,id=GetID()
local SET_SUCCUBUS_GIRL=SET_SUCCUBUS_GIRL or 0xe77
local NECTAR_ID=159850

function s.initial_effect(c)
	c:EnableReviveLimit()
	-- Also treated as Fiend
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_RACE)
	e0:SetValue(RACE_FIEND)
	c:RegisterEffect(e0)
	-- Must be Special Summoned by its own procedure
	local es=Effect.CreateEffect(c)
	es:SetType(EFFECT_TYPE_SINGLE)
	es:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	es:SetCode(EFFECT_SPSUMMON_CONDITION)
	es:SetValue(aux.FALSE)
	c:RegisterEffect(es)
	-- Special Summon procedure (once per turn): control 79900, 10+ Sage's Nectar in GY, pay 4000 LP, send 1 face-up 59850 to GY
	local ep=Effect.CreateEffect(c)
	ep:SetType(EFFECT_TYPE_FIELD)
	ep:SetCode(EFFECT_SPSUMMON_PROC)
	ep:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	ep:SetRange(LOCATION_EXTRA)
	ep:SetCountLimit(1,id,EFFECT_COUNT_CODE_OATH)
	ep:SetCondition(s.spcon)
	ep:SetTarget(s.sptg)
	ep:SetOperation(s.spop)
	c:RegisterEffect(ep)
	-- ① Gains 400 ATK per Succubus Girl Spell in GY
	local e1=Effect.CreateEffect(c)
	e1:SetType(EFFECT_TYPE_SINGLE)
	e1:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e1:SetRange(LOCATION_MZONE)
	e1:SetCode(EFFECT_UPDATE_ATTACK)
	e1:SetValue(s.atkval)
	c:RegisterEffect(e1)
	-- ②a Quick Effect: negate opponent Spell/Trap activation & destroy (1/turn)
	local e2=Effect.CreateEffect(c)
	e2:SetCategory(CATEGORY_NEGATE+CATEGORY_DESTROY)
	e2:SetType(EFFECT_TYPE_QUICK_O)
	e2:SetCode(EVENT_CHAINING)
	e2:SetProperty(EFFECT_FLAG_DAMAGE_STEP+EFFECT_FLAG_DAMAGE_CAL)
	e2:SetRange(LOCATION_MZONE)
	e2:SetCountLimit(1,id+200000)
	e2:SetCondition(s.negstcon)
	e2:SetCost(s.negcost)
	e2:SetTarget(s.negtg)
	e2:SetOperation(s.negop)
	c:RegisterEffect(e2)
	-- ②b Quick Effect: negate opponent Monster effect activation & destroy (1/turn)
	local e2b=e2:Clone()
	e2b:SetCountLimit(1,id+300000)
	e2b:SetCondition(s.negmcon)
	c:RegisterEffect(e2b)
	-- ③ Main Phase ignition (original owner): lose 500 LP, generate Sage's Nectar, optionally recover 1 banished Succubus Girl S/T
	local e3=Effect.CreateEffect(c)
	e3:SetCategory(CATEGORY_TOHAND)
	e3:SetType(EFFECT_TYPE_IGNITION)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1,id+100000)
	e3:SetCondition(s.mpcon)
	e3:SetOperation(s.mpop)
	c:RegisterEffect(e3)
end

function s.bedfilter(c)
	return c:IsFaceup() and c:IsCode(79900)
end
function s.bsgfilter(c,tp,sc)
	return c:IsFaceup() and c:IsCode(59850) and c:IsAbleToGraveAsCost()
		and Duel.GetLocationCountFromEx(tp,tp,c,sc)>0
end
function s.spcon(e,c)
	if c==nil then return true end
	local tp=c:GetControler()
	return Duel.IsExistingMatchingCard(s.bedfilter,tp,LOCATION_SZONE+LOCATION_FZONE,0,1,nil)
		and Duel.GetMatchingGroupCount(Card.IsCode,tp,LOCATION_GRAVE,0,nil,NECTAR_ID)>=10
		and Duel.CheckLPCost(tp,4000)
		and Duel.IsExistingMatchingCard(s.bsgfilter,tp,LOCATION_MZONE,0,1,nil,tp,c)
end
function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk,c)
	local g=Duel.GetMatchingGroup(s.bsgfilter,tp,LOCATION_MZONE,0,nil,tp,c)
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_TOGRAVE)
	local tc=g:SelectUnselect(nil,tp,false,true,1,1)
	if tc then
		e:SetLabelObject(tc)
		return true
	end
	return false
end
function s.spop(e,tp,eg,ep,ev,re,r,rp,c)
	local tc=e:GetLabelObject()
	Era.Trigger(c,"summon_magia",c,0,c,tp)
	Duel.PayLPCost(tp,4000)
	Duel.SendtoGrave(tc,REASON_COST)
end

function s.sgspell(c)
	return c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_SPELL)
end
function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(s.sgspell,c:GetControler(),LOCATION_GRAVE,0,nil)*400
end

function s.negstcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_SPELL+TYPE_TRAP) and Duel.IsChainNegatable(ev)
end
function s.negmcon(e,tp,eg,ep,ev,re,r,rp)
	return rp==1-tp and re:IsActiveType(TYPE_MONSTER) and Duel.IsChainNegatable(ev)
end
function s.cfilter(c)
	return s.sgspell(c) and c:IsAbleToRemoveAsCost()
end
function s.negcost(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return Duel.IsExistingMatchingCard(s.cfilter,tp,LOCATION_GRAVE,0,2,nil) end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_REMOVE)
	local g=Duel.SelectMatchingCard(tp,s.cfilter,tp,LOCATION_GRAVE,0,2,2,nil)
	Duel.Remove(g,POS_FACEUP,REASON_COST)
end
function s.negtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then return true end
	Duel.SetOperationInfo(0,CATEGORY_NEGATE,eg,1,0,0)
	if re:GetHandler():IsRelateToEffect(re) and re:GetHandler():IsDestructable() then
		Duel.SetOperationInfo(0,CATEGORY_DESTROY,eg,1,0,0)
	end
end
function s.negop(e,tp,eg,ep,ev,re,r,rp)
	if Duel.NegateActivation(ev) and re:GetHandler():IsRelateToEffect(re) then
		Duel.Destroy(eg,REASON_EFFECT)
	end
end

function s.mpcon(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	return c:GetControler()==c:GetOwner()
end
function s.rmthfilter(c)
	return c:IsFaceup() and c:IsSetCard(SET_SUCCUBUS_GIRL) and c:IsType(TYPE_SPELL+TYPE_TRAP) and c:IsAbleToHand()
end
function s.mpop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	Era.Trigger(c,"price",c,0,c,tp)
	if Duel.GetFlagEffect(tp,79905)==0 then
		Duel.SetLP(tp,math.max(0,Duel.GetLP(tp)-500))
	end
	local tok=Duel.CreateToken(tp,NECTAR_ID)
	Duel.SendtoGrave(tok,REASON_EFFECT)
	if Duel.GetLP(tp)>0 and Duel.IsExistingMatchingCard(s.rmthfilter,tp,LOCATION_REMOVED,0,1,nil)
		and Duel.SelectYesNo(tp,aux.Stringid(id,0)) then
		Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_ATOHAND)
		local g=Duel.SelectMatchingCard(tp,s.rmthfilter,tp,LOCATION_REMOVED,0,1,1,nil)
		if #g>0 then
			Duel.SendtoHand(g,nil,REASON_EFFECT)
			Duel.ConfirmCards(1-tp,g)
		end
	end
end
