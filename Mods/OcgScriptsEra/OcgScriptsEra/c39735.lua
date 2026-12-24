--39735 ドラゴンズペットハーピィ・ガール (Dragon's Pet Harpie Girl)
local s,id=GetID()
function s.initial_effect(c)
	--Rule name: always treated as "Harpie Girl" (34100324)
	local e0=Effect.CreateEffect(c)
	e0:SetType(EFFECT_TYPE_SINGLE)
	e0:SetProperty(EFFECT_FLAG_CANNOT_DISABLE+EFFECT_FLAG_UNCOPYABLE)
	e0:SetCode(EFFECT_ADD_CODE)
	e0:SetValue(34100324)
	c:RegisterEffect(e0)
	--① Main Phase, if you control a face-up male "Harpie" monster: SS self from hand or GY
	local e1=Effect.CreateEffect(c)
	e1:SetDescription(aux.Stringid(id,0))
	e1:SetCategory(CATEGORY_SPECIAL_SUMMON)
	e1:SetType(EFFECT_TYPE_IGNITION)
	e1:SetRange(LOCATION_HAND+LOCATION_GRAVE)
	e1:SetCountLimit(1,id)
	e1:SetCondition(s.spcon)
	e1:SetTarget(s.sptg)
	e1:SetOperation(s.spop)
	c:RegisterEffect(e1)
	--② Male "Harpie" monsters you control gain 100 ATK per female "Harpie" monster on your field and in your GY
	local e2=Effect.CreateEffect(c)
	e2:SetType(EFFECT_TYPE_FIELD)
	e2:SetCode(EFFECT_UPDATE_ATTACK)
	e2:SetRange(LOCATION_MZONE)
	e2:SetTargetRange(LOCATION_MZONE,0)
	e2:SetCondition(s.spcon)
	e2:SetTarget(s.atktg)
	e2:SetValue(s.atkval)
	c:RegisterEffect(e2)
	--Reaction (JP 39735 L138-143): End Phase oral service to male "Harpie" dragon
	local e3=Effect.CreateEffect(c)
	e3:SetType(EFFECT_TYPE_FIELD+EFFECT_TYPE_CONTINUOUS)
	e3:SetCode(EVENT_PHASE+PHASE_END)
	e3:SetRange(LOCATION_MZONE)
	e3:SetCountLimit(1)
	e3:SetCondition(s.spcon)
	e3:SetOperation(s.reacop)
	c:RegisterEffect(e3)
end

function s.maleharpie(c)
	return c:IsFaceup() and c:IsSetCard(SET_HARPIE) and Era.IsMale(c)
end

function s.spcon(e,tp,eg,ep,ev,re,r,rp)
	return Duel.IsExistingMatchingCard(s.maleharpie,e:GetHandlerPlayer(),LOCATION_MZONE,0,1,nil)
end

function s.sptg(e,tp,eg,ep,ev,re,r,rp,chk)
	local c=e:GetHandler()
	if chk==0 then
		return Duel.GetLocationCount(tp,LOCATION_MZONE)>0
			and c:IsCanBeSpecialSummoned(e,0,tp,false,false)
	end
	Duel.SetOperationInfo(0,CATEGORY_SPECIAL_SUMMON,c,1,0,0)
end

function s.spop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	if c:IsRelateToEffect(e) and Duel.GetLocationCount(tp,LOCATION_MZONE)>0 then
		Duel.SpecialSummon(c,0,tp,tp,false,false,POS_FACEUP)
	end
end

function s.atktg(e,c)
	return c:IsSetCard(SET_HARPIE) and Era.IsMale(c)
end

function s.femfilter(c)
	return c:IsType(TYPE_MONSTER) and c:IsSetCard(SET_HARPIE) and Era.IsFemale(c)
		and (c:IsLocation(LOCATION_GRAVE) or c:IsFaceup())
end

function s.atkval(e,c)
	return Duel.GetMatchingGroupCount(s.femfilter,e:GetHandlerPlayer(),LOCATION_MZONE+LOCATION_GRAVE,0,nil)*100
end

function s.reacop(e,tp,eg,ep,ev,re,r,rp)
	local c=e:GetHandler()
	local dragon=Duel.GetFirstMatchingCard(s.maleharpie,tp,LOCATION_MZONE,0,nil)
	if dragon then
		Era.Trigger(c,"reaction",c,100,dragon)
	end
end
