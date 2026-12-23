--A強制合体閃術－ゼロ・エンゲージS.P.E.C.T.R.A / A-Surgical Striker - Zero Engage S.P.E.C.T.R.A.
local s,id=c39716,39716
function s.initial_effect(c)
	--Link Summon: 2+ monsters, including an "A-Sky Striker Ace" monster (Link-4)
	c:EnableReviveLimit()
	aux.AddLinkProcedure(c,nil,2,4,s.lcheck)
	--Must be Link Summoned
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_SPSUMMON_CONDITION)
	e0:SetValue(aux.lnklimit)
	c:RegisterEffect(e0)
	--① HOPT: On SS when you control no other monsters and have >=3 open S/T zones: equip 3 Female monsters from Extra Deck
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_EQUIP)
	e1:SetType(EFFECT_TYPE_SINGLE+EFFECT_TYPE_TRIGGER_O)
	e1:SetProperty(EFFECT_FLAG_DELAY)
	e1:SetCode(EVENT_SPSUMMON_SUCCESS)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.eqcon)
	e1:SetTarget(s.eqtg)
	e1:SetOperation(s.eqop)
	c:RegisterEffect(e1)
	--② Continuous: Gains 500 ATK for each Female Monster Card in your S/T Zone
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_SINGLE)
	e2:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetRange(LOCATION_MZONE)
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	--③ While equipped: unaffected by other cards' effects
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_SINGLE)
	e3:SetProperty(EFFECT_FLAG_SINGLE_RANGE)
	e3:SetCode(EFFECT_IMMUNE_EFFECT)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCondition(s.hveq)
	e3:SetValue(s.efilter)
	c:RegisterEffect(e3)
	--③b While equipped: monsters on either field cannot be destroyed by battle
	local e4=Effect.CreateEffect(c)
	e4:SetType(EFFECT_TYPE_FIELD)
	e4:SetCode(EFFECT_INDESTRUCTABLE_BATTLE)
	e4:SetRange(LOCATION_MZONE)
	e4:SetTargetRange(LOCATION_MZONE,LOCATION_MZONE)
	e4:SetCondition(s.hveq)
	e4:SetValue(1)
	c:RegisterEffect(e4)
	--③c While equipped: opponent's face-up monsters have their effects negated
	local e5=Effect.CreateEffect(c)
	e5:SetType(EFFECT_TYPE_FIELD)
	e5:SetCode(EFFECT_DISABLE)
	e5:SetRange(LOCATION_MZONE)
	e5:SetTargetRange(0,LOCATION_MZONE)
	e5:SetCondition(s.hveq)
	c:RegisterEffect(e5)
	--Reaction event (End Phase): living power parts on equipped Female monsters
	local e6=Effect.CreateEffect(c)
	e6:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e6:SetCode(EVENT_PHASE+PHASE_END)
	e6:SetRange(LOCATION_MZONE)
	e6:SetCountLimit(1)
	e6:SetCondition(s.hveq)
	e6:SetOperation(s.partop)
	c:RegisterEffect(e6)
end

function s.lcheck(g,lc)
	return g:IsExists(Card.IsLinkSetCard,1,nil,SET_A_SKY_STRIKER_ACE)
end

function s.eqcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.GetFieldGroupCount(tp,LOCATION_MZONE,0)==1
end
function s.exfem(c)
	return c:IsType(TYPE_MONSTER) and Era.IsFemale(c) and not c:IsForbidden()
end
function s.eqtg(e,tp,eg,ep,ev,re,r,rp,chk)
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_SZONE)>=3
			and Duel.IsExistingMatchingCard(s.exfem,tp,LOCATION_EXTRA,0,3,nil)
	end
	Duel.SetOperationInfo(0,CATEGORY_EQUIP,nil,3,tp,LOCATION_EXTRA)
end
function s.eqop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if not c:IsRelateToEffect(e) or c:IsFacedown() then return end
	if Duel.GetLocationCount(tp,LOCATION_SZONE)<3 then return end
	Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP)
	local g=Duel.SelectMatchingCard(tp,s.exfem,tp,LOCATION_EXTRA,0,3,3,nil)
	if #g<3 then return end
	local equipped=Group.CreateGroup()
	for tc in aux.Next(g) do
		if Duel.Equip(tp,tc,c,true,true) then
			local e1=Effect.CreateEffect(c)
			e1:SetType(EFFECT_TYPE_SINGLE)
			e1:SetCode(EFFECT_EQUIP_LIMIT)
			e1:SetProperty(EFFECT_FLAG_OWNER_RELATE)
			e1:SetValue(function(e,ec) return e:GetOwner()==ec end)
			e1:SetReset(RESET_EVENT+RESETS_STANDARD)
			tc:RegisterEffect(e1)
			equipped:AddCard(tc)
		end
	end
	Duel.EquipComplete()
	-- JP 39716 L151-163 has no EROTIC_MOVE on equip; living_parts fires only in End Phase (L192-205).
end

function s.stfem(c)
	return c:IsFaceup() and (c:GetOriginalType()&TYPE_MONSTER)~=0 and Era.IsFemale(c)
end
function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(s.stfem,c:GetControler(),LOCATION_SZONE,0,nil)*500
end

function s.hveq(e)
	return e:GetHandler():GetEquipCount()>0
end
function s.efilter(e,te)
	return te:GetOwner()~=e:GetOwner()
end

function s.partop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local g=c:GetEquipGroup():Filter(s.stfem,nil)
	if #g>0 then
		Era.Trigger(c,"living_parts",g,0,c)
	end
end
